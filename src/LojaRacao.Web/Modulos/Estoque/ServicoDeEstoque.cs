using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Estoque;

/// <summary>Lote como aparece na lista. Não leva o custo, que o Balcão não pode ver.</summary>
public record LoteNaLista(long Id, string Codigo, DateOnly Validade, int Saldo, int DiasParaVencer)
{
    public bool Vencido => DiasParaVencer < 0;
}

public record ProdutoNaLista(Produto Produto, IReadOnlyList<LoteNaLista> Lotes)
{
    /// <summary>Regra E1: lotes com saldo e não vencidos.</summary>
    public int Disponivel { get; } = Lotes.Where(l => !l.Vencido).Sum(l => l.Saldo);
    public bool AbaixoDoMinimo => Produto.Ativo && Disponivel < Produto.Minimo;
}

/// <summary>O que vai acontecer ao abrir um saco.</summary>
public record Abertura(Produto Saco, Produto Granel, Lote Lote);

/// <summary>O que a compra deixou para pagar. O valor é a quantidade vezes o custo da entrada.</summary>
public record CompraAPagar(string Fornecedor, DateOnly Vencimento);

/// <summary>Quanto saiu de cada lote.</summary>
public record Consumo(Lote Lote, int Quantidade);

/// <summary>
/// Entradas, baixas e aberturas. Todo saldo muda por <see cref="Movimentar"/>, que grava o movimento junto (regra E7).
/// Ordem dos bloqueios: produto, depois lotes por produto, validade e id. O produto usa NO KEY UPDATE para não
/// travar quem só grava referências a ele, como a venda.
/// </summary>
public class ServicoDeEstoque(LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio, ServicoDaLoja loja, ServicoDeContas contas)
{
    public const int MinimoDaJustificativa = 10;

    /// <summary>Produtos ativos e desativados que ainda têm saldo. Com <paramref name="todos"/>, inclui os demais.</summary>
    public async Task<List<ProdutoNaLista>> ListarAsync(bool todos = false)
    {
        var hoje = await loja.HojeAsync();
        var lotes = (await db.Lotes.AsNoTracking().Where(l => l.Saldo > 0).OrderBy(l => l.Validade).ThenBy(l => l.Id)
                .Select(l => new { l.ProdutoId, l.Id, l.Codigo, l.Validade, l.Saldo }).ToListAsync())
            .ToLookup(l => l.ProdutoId, l => new LoteNaLista(l.Id, l.Codigo, l.Validade, l.Saldo, l.Validade.DayNumber - hoje.DayNumber));
        var produtos = await db.Produtos.AsNoTracking().OrderByDescending(p => p.Ativo).ThenBy(p => p.Nome).ToListAsync();
        return [.. produtos.Where(p => todos || p.Ativo || lotes[p.Id].Any()).Select(p => new ProdutoNaLista(p, [.. lotes[p.Id]]))];
    }

    /// <summary>Quantidade em unidades ou quilos, como digitada. Nulo quando o produto não existe nesta loja.</summary>
    /// <param name="pagar">Preenchido, lança também a conta a pagar, na mesma transação.</param>
    public Task<Resultado?> RegistrarEntradaAsync(
        long produtoId, decimal quantidade, decimal custo, string codigo, DateOnly validade, CompraAPagar? pagar = null) =>
        db.EmTransacaoAsync(async () =>
        {
            var produto = (await BloquearProdutosAsync(produtoId)).SingleOrDefault();
            if (produto is null) return null;
            if (!produto.Ativo) return Resultado.Falha("Este produto está desativado. Peça à Gerência para reativar.");
            if (Medida.Guardar(quantidade, produto.Unidade) is not (> 0 and var recebido))
                return Resultado.Falha(QuantidadeInvalida(produto.Unidade));
            if (!Medida.EhDinheiro(custo)) return Resultado.Falha("Confira o custo, com até duas casas depois da vírgula.");
            codigo = codigo.Trim().ToUpperInvariant();
            if (codigo == "") return Resultado.Falha("Informe o lote.");
            if (validade <= await loja.HojeAsync()) return Resultado.Falha("A validade precisa ser uma data futura.");

            var lotes = await BloquearLotesAsync(produtoId);
            if (OutraValidade(lotes, codigo, validade) is { } outra)
                return Resultado.Falha($"O lote {codigo} já existe com validade {outra:dd/MM/yyyy}. Confira o lote e a data na embalagem.");

            var lote = await EntrarNoLoteAsync(lotes, produtoId, codigo, validade, custo, recebido, TiposDeMovimento.Entrada);
            auditor.Registrar("Registrou entrada", "lote", lote.Id,
                depois: new { Produto = produto.Nome, Lote = codigo, Validade = validade, Quantidade = recebido, produto.Unidade, Custo = custo });
            if (pagar is not null && await contas.LancarNaTransacaoAsync(new(pagar.Fornecedor, $"{produto.Nome}, lote {codigo}",
                    Medida.Valor(recebido, produto.Unidade, custo), pagar.Vencimento)) is { } erro)
                return Resultado.Falha(erro);
            return Resultado.Sucesso;
        });

    /// <summary>Nulo quando não existe, é de outra loja ou já está sem saldo.</summary>
    public async Task<(Lote Lote, Produto Produto)?> ObterLoteAsync(long id)
    {
        var achado = await (from l in db.Lotes.AsNoTracking()
                            join p in db.Produtos on l.ProdutoId equals p.Id
                            where l.Id == id && l.Saldo > 0
                            select new { Lote = l, Produto = p }).SingleOrDefaultAsync();
        return achado is null ? null : (achado.Lote, achado.Produto);
    }

    public Task<Resultado?> DarBaixaAsync(long loteId, decimal quantidade, string justificativa) => db.EmTransacaoAsync(async () =>
    {
        var lote = await db.Lotes
            .FromSql($"SELECT * FROM lote WHERE loja_id = {atual.Id} AND id = {loteId} FOR UPDATE").SingleOrDefaultAsync();
        if (lote is null) return null;
        var produto = await db.Produtos.AsNoTracking().SingleAsync(p => p.Id == lote.ProdutoId);

        justificativa = justificativa.Trim();
        if (justificativa.Length < MinimoDaJustificativa)
            return Resultado.Falha($"Escreva a justificativa com pelo menos {MinimoDaJustificativa} caracteres.");
        if (Medida.Guardar(quantidade, produto.Unidade) is not (> 0 and var perdido))
            return Resultado.Falha(QuantidadeInvalida(produto.Unidade));
        if (perdido > lote.Saldo)
            return Resultado.Falha($"O lote {lote.Codigo} só tem {Medida.Texto(lote.Saldo, produto.Unidade)}.");

        Movimentar(lote, -perdido, TiposDeMovimento.Baixa, justificativa);
        auditor.Registrar("Deu baixa", "lote", lote.Id,
            depois: new
            {
                Produto = produto.Nome, Lote = lote.Codigo, Quantidade = perdido, produto.Unidade,
                Perda = Medida.Valor(perdido, produto.Unidade, lote.Custo),
            },
            justificativa: justificativa);
        return Resultado.Sucesso;
    });

    /// <summary>Nulo quando o produto não existe nesta loja. Com erro, diz por que não dá para abrir.</summary>
    public async Task<(Abertura? Abertura, string? Erro)?> PreverAberturaAsync(long produtoId)
    {
        var saco = await db.Produtos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == produtoId);
        if (saco is null) return null;
        var granel = await db.Produtos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == saco.GranelId);
        var lotes = await db.Lotes.AsNoTracking().Where(l => l.ProdutoId == saco.Id || l.ProdutoId == saco.GranelId).ToListAsync();
        return Abrir(saco, granel, lotes, await loja.HojeAsync());
    }

    /// <summary>Regra E6. O lote é sempre o que vence antes, como na venda.</summary>
    public Task<Resultado?> AbrirSacoAsync(long produtoId) => db.EmTransacaoAsync(async () =>
    {
        // O destino é lido antes do bloqueio só para bloquear os dois na ordem certa, e conferido depois.
        var destino = await db.Produtos.Where(p => p.Id == produtoId).Select(p => p.GranelId).SingleOrDefaultAsync();
        var produtos = await BloquearProdutosAsync([produtoId, .. destino is { } d ? [d] : Array.Empty<long>()]);
        var saco = produtos.Find(p => p.Id == produtoId);
        if (saco is null) return null;
        if (saco.GranelId != destino) return Resultado.Falha("O cadastro mudou agora mesmo. Confira e tente de novo.");

        var lotes = await BloquearLotesAsync([.. produtos.Select(p => p.Id)]);
        var hoje = await loja.HojeAsync();
        var (abertura, erro) = Abrir(saco, produtos.Find(p => p.Id == destino), lotes, hoje);
        if (abertura is not { Granel: var granel, Lote: var origem }) return Resultado.Falha(erro!);

        var custoPorQuilo = CustoPorQuilo(origem.Custo, saco.PesoG!.Value);
        Movimentar(origem, -1, TiposDeMovimento.Abertura);
        var aberto = await EntrarNoLoteAsync([.. lotes.Where(l => l.ProdutoId == granel.Id)], granel.Id,
            origem.Codigo, origem.Validade, custoPorQuilo, saco.PesoG.Value, TiposDeMovimento.Abertura);

        auditor.Registrar("Abriu saco", "lote", origem.Id, depois: new
        {
            Produto = saco.Nome, Lote = origem.Codigo, Granel = granel.Nome, LoteGranelId = aberto.Id,
            Gramas = saco.PesoG.Value, CustoPorQuilo = custoPorQuilo,
        });
        return Resultado.Sucesso;
    });

    public static decimal CustoPorQuilo(decimal custoDoSaco, int pesoG) => Medida.Centavos(custoDoSaco * 1000m / pesoG);

    private static (Abertura?, string?) Abrir(Produto saco, Produto? granel, List<Lote> lotes, DateOnly hoje)
    {
        if (granel is null || saco.PesoG is null) return (null, "Este produto não está ligado a um produto a granel.");
        if (!granel.Ativo) return (null, $"O produto {granel.Nome} está desativado. Peça à Gerência para reativar.");
        if (Vendaveis(lotes.Where(l => l.ProdutoId == saco.Id), hoje).FirstOrDefault() is not { } origem)
            return (null, "Não há saco fechado dentro da validade.");
        if (OutraValidade(lotes.Where(l => l.ProdutoId == granel.Id), origem.Codigo, origem.Validade) is { } outra)
            return (null, $"O lote {origem.Codigo} já existe no granel com validade {outra:dd/MM/yyyy}. Confira a data na embalagem.");
        return (new(saco, granel, origem), null);
    }

    // As partes abaixo são também a base da venda e do estorno. Use só dentro de uma transação.

    /// <summary>Bloqueia todos os lotes dos produtos, sempre na mesma ordem, para evitar travamento mútuo.</summary>
    public async Task<List<Lote>> BloquearLotesAsync(params long[] produtoIds) =>
        [.. (await db.Lotes.FromSql($"""
            SELECT * FROM lote WHERE loja_id = {atual.Id} AND produto_id = ANY({produtoIds})
            ORDER BY produto_id, validade, id FOR UPDATE
            """).ToListAsync()).OrderBy(l => l.ProdutoId).ThenBy(l => l.Validade).ThenBy(l => l.Id)];

    /// <summary>
    /// Regra E2: tira primeiro do lote que vence antes. <paramref name="lotes"/> são os já bloqueados de um produto.
    /// Nulo, sem mudar nada, quando o saldo disponível não chega.
    /// </summary>
    public IReadOnlyList<Consumo>? Consumir(IEnumerable<Lote> lotes, int quantidade, DateOnly hoje, string tipo, VendaItem? item = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantidade);
        var vendaveis = Vendaveis(lotes, hoje);
        if (Disponivel(vendaveis, hoje) < quantidade) return null;

        var consumos = new List<Consumo>();
        foreach (var lote in vendaveis)
        {
            if (quantidade == 0) break;
            var parte = Math.Min(lote.Saldo, quantidade);
            Movimentar(lote, -parte, tipo, item: item);
            consumos.Add(new(lote, parte));
            quantidade -= parte;
        }
        return consumos;
    }

    /// <summary>Desfaz a saída de cada item, no mesmo lote, mesmo que ele já tenha vencido.</summary>
    public async Task DevolverAsync(List<VendaItem> itens)
    {
        var porId = itens.ToDictionary(i => i.Id);
        var saidas = await db.MovimentosDeEstoque.AsNoTracking()
            .Where(m => m.VendaItemId != null && porId.Keys.Contains(m.VendaItemId.Value) && m.Tipo == TiposDeMovimento.Venda).ToListAsync();
        var lotes = (await BloquearLotesAsync([.. itens.Select(i => i.ProdutoId).Distinct().Order()])).ToDictionary(l => l.Id);
        foreach (var saida in saidas)
            Movimentar(lotes[saida.LoteId], -saida.Quantidade, TiposDeMovimento.Estorno, item: porId[saida.VendaItemId!.Value]);
    }

    private void Movimentar(Lote lote, int quantidade, string tipo, string? motivo = null, VendaItem? item = null)
    {
        lote.Saldo = checked(lote.Saldo + quantidade);
        db.MovimentosDeEstoque.Add(new MovimentoDeEstoque
        {
            // A loja já preenchida deixa o EF ligar o movimento a um item que ainda não tem número.
            LojaId = lote.LojaId, VendaItem = item,
            LoteId = lote.Id, Tipo = tipo, Quantidade = quantidade, Motivo = motivo, CriadoEm = relogio.GetUtcNow(),
            UsuarioId = atual.Pessoa,
        });
    }

    /// <summary>Soma ao lote igual ou cria outro. Mesmo código com custo diferente vira outro registro.</summary>
    private async Task<Lote> EntrarNoLoteAsync(
        List<Lote> lotes, long produtoId, string codigo, DateOnly validade, decimal custo, int quantidade, string tipo)
    {
        var lote = lotes.Find(l => l.Codigo == codigo && l.Validade == validade && l.Custo == custo);
        if (lote is null)
        {
            lote = new Lote { ProdutoId = produtoId, Codigo = codigo, Validade = validade, Custo = custo, CriadoEm = relogio.GetUtcNow() };
            db.Lotes.Add(lote);
            await db.SaveChangesAsync();
        }
        Movimentar(lote, quantidade, tipo);
        return lote;
    }

    private Task<List<Produto>> BloquearProdutosAsync(params long[] ids) =>
        db.Produtos.FromSql($"""
            SELECT * FROM produto WHERE loja_id = {atual.Id} AND id = ANY({ids}) ORDER BY id FOR NO KEY UPDATE
            """).ToListAsync();

    /// <summary>Regra E1.</summary>
    public static int Disponivel(IEnumerable<Lote> lotes, DateOnly hoje) => checked(Vendaveis(lotes, hoje).Sum(l => l.Saldo));

    /// <summary>Regras E1 a E3: com saldo, vendável até o próprio dia da validade, na ordem de saída.</summary>
    private static List<Lote> Vendaveis(IEnumerable<Lote> lotes, DateOnly hoje) =>
        [.. lotes.Where(l => l.Saldo > 0 && l.Validade >= hoje).OrderBy(l => l.Validade).ThenBy(l => l.Id)];

    /// <summary>Regra E5: o mesmo código, no mesmo produto, tem uma validade só.</summary>
    private static DateOnly? OutraValidade(IEnumerable<Lote> lotes, string codigo, DateOnly validade) =>
        lotes.FirstOrDefault(l => l.Codigo == codigo && l.Validade != validade)?.Validade;

    private static string QuantidadeInvalida(string unidade) => unidade == Unidades.Quilo
        ? "Informe a quantidade em quilos, maior que zero e com até três casas depois da vírgula."
        : "Este produto é contado em unidades inteiras. Informe um número maior que zero.";
}
