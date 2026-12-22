using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Financeiro;

public record DadosDaConta(string Fornecedor, string Descricao, decimal Valor, DateOnly Vencimento);

/// <param name="Quem">Fornecedor ou cliente.</param>
/// <param name="DiasParaVencer">Negativo depois do vencimento.</param>
public record ContaNaLista(ContaFinanceira Conta, string Quem, int DiasParaVencer)
{
    public bool Aberta => Conta.QuitadaEm is null;
}

public class ServicoDeContas(
    LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio, ServicoDaLoja loja, ServicoDeCaixa caixas)
{
    /// <summary>As abertas, da que vence antes para a que vence depois, e as quitadas hoje no fim.</summary>
    public async Task<List<ContaNaLista>> ListarAsync(string tipo)
    {
        var hoje = await loja.HojeAsync();
        var (desde, _) = await loja.PeriodoAsync(hoje, hoje);
        var contas = await (from conta in db.Contas.AsNoTracking()
                            join c in db.Clientes on conta.ClienteId equals c.Id into clientes
                            from cliente in clientes.DefaultIfEmpty()
                            where conta.Tipo == tipo && conta.CanceladaEm == null && (conta.QuitadaEm == null || conta.QuitadaEm >= desde)
                            orderby conta.QuitadaEm != null, conta.Vencimento, conta.Id
                            select new { Conta = conta, Cliente = cliente!.Nome }).ToListAsync();
        return [.. contas.Select(c => new ContaNaLista(
            c.Conta, c.Conta.Fornecedor ?? c.Cliente ?? "Sem nome", c.Conta.Vencimento.DayNumber - hoje.DayNumber))];
    }

    public async Task<Resultado> LancarAsync(DadosDaConta dados) => (await db.EmTransacaoAsync(async () =>
        await LancarNaTransacaoAsync(dados) is { } erro ? Resultado.Falha(erro) : Resultado.Sucesso))!;

    /// <summary>Também para a entrada de estoque, dentro da transação dela. Devolve o que precisa ser corrigido.</summary>
    public async Task<string?> LancarNaTransacaoAsync(DadosDaConta dados)
    {
        if (string.IsNullOrWhiteSpace(dados.Fornecedor)) return "Informe para quem é a conta.";
        if (string.IsNullOrWhiteSpace(dados.Descricao)) return "Informe a descrição da conta.";
        if (dados.Valor <= 0 || !Medida.EhDinheiro(dados.Valor)) return "O valor da conta precisa ser maior que zero, com até duas casas depois da vírgula.";
        if (dados.Vencimento < new DateOnly(2000, 1, 1) || dados.Vencimento > (await loja.HojeAsync()).AddYears(10))
            return "Confira o ano do vencimento.";

        var conta = new ContaFinanceira
        {
            Tipo = TiposDeConta.Pagar, Fornecedor = dados.Fornecedor.Trim(), Descricao = dados.Descricao.Trim(),
            Valor = dados.Valor, Vencimento = dados.Vencimento,
        };
        db.Contas.Add(conta);
        await db.SaveChangesAsync();
        auditor.Registrar("Lançou conta a pagar", "conta", conta.Id,
            depois: new { conta.Fornecedor, conta.Descricao, conta.Valor, conta.Vencimento });
        return null;
    }

    /// <summary>Não mexe no caixa: quem paga com dinheiro da gaveta registra a retirada. Nulo quando não existe nesta loja.</summary>
    public Task<Resultado?> PagarAsync(long contaId) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(contaId) is not { Tipo: TiposDeConta.Pagar } conta) return null;
        if (conta.QuitadaEm is not null) return Resultado.Falha("Esta conta já foi paga.");
        if (conta.CanceladaEm is not null) return Resultado.Falha("Esta conta foi cancelada.");

        conta.QuitadaEm = relogio.GetUtcNow();
        auditor.Registrar("Pagou conta", "conta", conta.Id, depois: new { conta.Fornecedor, conta.Descricao, conta.Valor });
        return Resultado.Sucesso;
    });

    public Task<ContaFinanceira?> ObterAPagarAsync(long contaId) =>
        db.Contas.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contaId && c.Tipo == TiposDeConta.Pagar);

    /// <summary>Para conta lançada errado. O fiado só é cancelado pelo estorno da venda. Nulo quando não existe nesta loja.</summary>
    public Task<Resultado?> CancelarAsync(long contaId, string justificativa) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(contaId) is not { Tipo: TiposDeConta.Pagar } conta) return null;
        if (conta.QuitadaEm is not null) return Resultado.Falha("Esta conta já foi paga e não pode ser cancelada.");
        if (conta.CanceladaEm is not null) return Resultado.Falha("Esta conta já foi cancelada.");
        justificativa = justificativa.Trim();
        if (justificativa.Length < ServicoDeEstoque.MinimoDaJustificativa)
            return Resultado.Falha($"Escreva a justificativa com pelo menos {ServicoDeEstoque.MinimoDaJustificativa} caracteres.");

        conta.CanceladaEm = relogio.GetUtcNow();
        auditor.Registrar("Cancelou conta a pagar", "conta", conta.Id,
            depois: new { conta.Fornecedor, conta.Descricao, conta.Valor, conta.Vencimento }, justificativa: justificativa);
        return Resultado.Sucesso;
    });

    /// <summary>Regra F3: a conta é recebida inteira, e o valor entra no caixa aberto. Nulo quando não existe nesta loja.</summary>
    /// <param name="clienteId">O cliente da tela em que a pessoa está, ou nulo quando a tela mostra os de todos.</param>
    public Task<Resultado?> ReceberAsync(long? clienteId, long contaId, string meio) => db.EmTransacaoAsync(async () =>
    {
        var caixa = await caixas.BloquearAbertoParaVendaAsync();
        var conta = await BloquearAsync(contaId);
        if (conta is not { Tipo: TiposDeConta.Receber } || (clienteId is not null && conta.ClienteId != clienteId)) return null;
        if (conta.QuitadaEm is not null) return Resultado.Falha("Esta conta já foi recebida.");
        if (conta.CanceladaEm is not null) return Resultado.Falha("Esta conta foi cancelada pelo estorno da venda.");
        if (!Meios.Rotulos.ContainsKey(meio)) return Resultado.Falha("Escolha como o cliente pagou.");
        if (caixa is null) return Resultado.Falha(ServicoDeCaixa.Fechado);

        conta.QuitadaEm = relogio.GetUtcNow();
        caixas.Movimentar(caixa.Id, meio, conta.Valor, "Fiado: " + conta.Descricao, conta.VendaId, conta.Id);
        auditor.Registrar("Recebeu fiado", "conta", conta.Id, depois: new { conta.Valor, Meio = meio, conta.ClienteId });
        return Resultado.Sucesso;
    });

    private Task<ContaFinanceira?> BloquearAsync(long id) =>
        db.Contas.FromSql($"SELECT * FROM conta WHERE loja_id = {atual.Id} AND id = {id} FOR UPDATE").SingleOrDefaultAsync();
}
