using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Caixa;

public record ResumoDoCaixa(CaixaDaLoja Caixa, IReadOnlyList<MovimentoDeCaixa> Movimentos)
{
    public bool Aberto => Caixa.FechadoEm is null;
    /// <summary>Regra C2. No caixa fechado, o valor gravado no fechamento.</summary>
    public decimal Esperado => Caixa.Esperado ?? Caixa.Inicial + Total(Meios.Dinheiro);
    public decimal? Diferenca => Caixa.Contado - Caixa.Esperado;
    public decimal Total(string meio) => Movimentos.Where(m => m.Meio == meio).Sum(m => m.Valor);
}

public class ServicoDeCaixa(LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio)
{
    public const string Fechado = "O caixa está fechado. Abra o caixa para continuar.";
    private const string Mudou = "Este caixa já foi fechado. Atualize a página e confira.";
    private const string ValorInvalido = "Informe um valor em reais, com até duas casas depois da vírgula.";

    public Task<bool> EstaAbertoAsync() => db.Caixas.AnyAsync(c => c.FechadoEm == null);

    /// <summary>O caixa aberto ou, sem ele, o último fechado. Nulo quando a loja nunca abriu um.</summary>
    public async Task<ResumoDoCaixa?> ObterAsync()
    {
        var caixa = await db.Caixas.AsNoTracking().OrderBy(c => c.FechadoEm != null).ThenByDescending(c => c.Id).FirstOrDefaultAsync();
        return caixa is null ? null : new(caixa,
            await db.MovimentosDeCaixa.AsNoTracking().Where(m => m.CaixaId == caixa.Id).OrderByDescending(m => m.Id).ToListAsync());
    }

    public async Task<Resultado> AbrirAsync(decimal inicial)
    {
        if (!Medida.EhDinheiro(inicial)) return Resultado.Falha(ValorInvalido);
        try
        {
            return (await db.EmTransacaoAsync(async () =>
            {
                var caixa = new CaixaDaLoja { Inicial = inicial, AbertoEm = relogio.GetUtcNow(), AbertoPor = atual.Pessoa };
                db.Caixas.Add(caixa);
                await db.SaveChangesAsync();
                auditor.Registrar("Abriu o caixa", "caixa", caixa.Id, depois: new { caixa.Inicial });
                return Resultado.Sucesso;
            }))!;
        }
        catch (DbUpdateException e) when (e.Repetiu(LojaContexto.IndiceDoCaixaAberto))
        {
            // Regra C1, garantida pelo banco mesmo com duas aberturas no mesmo instante.
            return Resultado.Falha("O caixa já está aberto.");
        }
    }

    /// <param name="caixaId">O caixa que a pessoa estava vendo, para um formulário antigo não mexer no caixa seguinte.</param>
    public Task<Resultado?> RetirarAsync(long caixaId, decimal valor, string motivo) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(caixaId) is not { } caixa) return null;
        if (caixa.FechadoEm is not null) return Resultado.Falha(Mudou);
        if (valor <= 0 || !Medida.EhDinheiro(valor)) return Resultado.Falha(ValorInvalido);
        if (string.IsNullOrWhiteSpace(motivo)) return Resultado.Falha("Informe o motivo da retirada.");
        var esperado = await EsperadoAsync(caixa);
        if (valor > esperado) return Resultado.Falha($"Há {esperado:C} em dinheiro no caixa. Informe um valor de até esse total.");

        Movimentar(caixa.Id, Meios.Dinheiro, -valor, "Retirada: " + motivo.Trim());
        auditor.Registrar("Retirou do caixa", "caixa", caixa.Id, depois: new { Valor = valor }, justificativa: motivo.Trim());
        return Resultado.Sucesso;
    });

    public Task<Resultado?> FecharAsync(long caixaId, decimal contado) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(caixaId) is not { } caixa) return null;
        if (caixa.FechadoEm is not null) return Resultado.Falha(Mudou);
        if (!Medida.EhDinheiro(contado)) return Resultado.Falha(ValorInvalido);

        caixa.Esperado = await EsperadoAsync(caixa);
        caixa.Contado = contado;
        caixa.FechadoEm = relogio.GetUtcNow();
        caixa.FechadoPor = atual.Pessoa;
        auditor.Registrar("Fechou o caixa", "caixa", caixa.Id,
            depois: new { caixa.Esperado, caixa.Contado, Diferenca = contado - caixa.Esperado });
        return Resultado.Sucesso;
    });

    // Para vendas, estornos e recebimentos, dentro da transação deles.

    /// <summary>Também para recebimentos. Vários passam juntos, mas nenhum durante uma retirada, um estorno ou o fechamento.</summary>
    public Task<CaixaDaLoja?> BloquearAbertoParaVendaAsync() =>
        db.Caixas.FromSql($"SELECT * FROM caixa WHERE loja_id = {atual.Id} AND fechado_em IS NULL FOR SHARE").SingleOrDefaultAsync();

    public Task<CaixaDaLoja?> BloquearAbertoAsync() =>
        db.Caixas.FromSql($"SELECT * FROM caixa WHERE loja_id = {atual.Id} AND fechado_em IS NULL FOR UPDATE").SingleOrDefaultAsync();

    /// <summary>Regra C2: troco inicial mais entradas, menos retiradas e estornos, só em dinheiro.</summary>
    public async Task<decimal> EsperadoAsync(CaixaDaLoja caixa) =>
        caixa.Inicial + await db.MovimentosDeCaixa.Where(m => m.CaixaId == caixa.Id && m.Meio == Meios.Dinheiro).SumAsync(m => m.Valor);

    public void Movimentar(long caixaId, string meio, decimal valor, string descricao, long? vendaId = null, long? contaId = null) =>
        db.MovimentosDeCaixa.Add(new MovimentoDeCaixa
        {
            CaixaId = caixaId, Meio = meio, Valor = valor, Descricao = descricao, VendaId = vendaId, ContaId = contaId,
            UsuarioId = atual.Pessoa, CriadoEm = relogio.GetUtcNow(),
        });

    private Task<CaixaDaLoja?> BloquearAsync(long id) =>
        db.Caixas.FromSql($"SELECT * FROM caixa WHERE loja_id = {atual.Id} AND id = {id} FOR UPDATE").SingleOrDefaultAsync();
}
