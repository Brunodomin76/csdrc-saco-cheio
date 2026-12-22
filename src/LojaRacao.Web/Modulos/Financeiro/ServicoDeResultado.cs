using System.Data;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Financeiro;

public record VendasDoDia(DateOnly Dia, int Quantas, decimal Total)
{
    public decimal Media => Quantas == 0 ? 0 : Medida.Centavos(Total / Quantas);
}

/// <param name="Quantidade">Em unidades ou gramas.</param>
/// <param name="Vendido">Antes do desconto, que é da venda inteira e não de um produto.</param>
public record MargemDoProduto(string Produto, string Unidade, long Quantidade, decimal Vendido, decimal Custo)
{
    public decimal Margem => Vendido - Custo;
    public decimal? Percentual => Vendido == 0 ? null : Margem / Vendido;
}

public record ResultadoDoPeriodo(IReadOnlyList<VendasDoDia> Dias, IReadOnlyList<MargemDoProduto> Produtos, decimal Perdas)
{
    public decimal Vendido { get; } = Dias.Sum(d => d.Total);
    public decimal Custo { get; } = Produtos.Sum(p => p.Custo);
    public decimal Descontos => Produtos.Sum(p => p.Vendido) - Vendido;
    /// <summary>Vendas menos custo dos itens vendidos. Não desconta despesas nem perdas.</summary>
    public decimal MargemBruta => Vendido - Custo;
    public decimal? Percentual => Vendido == 0 ? null : MargemBruta / Vendido;
}

/// <summary>
/// De onde saem os números do Início e do Financeiro. A venda conta no dia em que foi feita, também no fiado e no
/// pagamento na entrega (regra F4), e deixa de contar quando é estornada.
/// </summary>
public class ServicoDeResultado(LojaContexto db, ServicoDaLoja loja)
{
    public const int DiasDoPeriodo = 14;

    /// <summary>Do mais antigo até hoje, com os dias sem venda. Não leva custo.</summary>
    public async Task<List<VendasDoDia>> VendasPorDiaAsync(int dias = DiasDoPeriodo)
    {
        var (hoje, vendas) = await VendasDesdeAsync(dias);
        var fuso = (await loja.FusoAsync()).Id;
        var porDia = await vendas
            .GroupBy(v => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(v.CriadaEm.UtcDateTime, fuso).Date)
            .Select(g => new { Dia = g.Key, Quantas = g.Count(), Total = g.Sum(v => v.Total) })
            .ToDictionaryAsync(g => DateOnly.FromDateTime(g.Dia));
        return [.. Enumerable.Range(1 - dias, dias).Select(hoje.AddDays).Select(dia =>
            porDia.TryGetValue(dia, out var d) ? new VendasDoDia(dia, d.Quantas, d.Total) : new VendasDoDia(dia, 0, 0))];
    }

    /// <summary>Com custo e margem: só para quem pode ver o Financeiro.</summary>
    public async Task<ResultadoDoPeriodo> ObterAsync(int dias = DiasDoPeriodo)
    {
        // As consultas veem o mesmo instante. Sem isto, uma venda feita entre elas entraria só em parte da conta.
        await using var instante = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var porDia = await VendasPorDiaAsync(dias);
        var (hoje, vendas) = await VendasDesdeAsync(dias);

        var produtos = await (from i in db.ItensDeVenda
                              join v in vendas on i.VendaId equals v.Id
                              join p in db.Produtos on i.ProdutoId equals p.Id
                              group i by new { p.Id, p.Nome, p.Unidade } into g
                              select new MargemDoProduto(g.Key.Nome, g.Key.Unidade,
                                  g.Sum(i => (long)i.Quantidade), g.Sum(i => i.Total), g.Sum(i => i.CustoTotal))).ToListAsync();

        // Regra E4, com o mesmo arredondamento da baixa.
        var (desde, ate) = await loja.PeriodoAsync(hoje.AddDays(1 - dias), hoje);
        var baixas = await (from m in db.MovimentosDeEstoque
                            join l in db.Lotes on m.LoteId equals l.Id
                            join p in db.Produtos on l.ProdutoId equals p.Id
                            where m.Tipo == TiposDeMovimento.Baixa && m.CriadoEm >= desde && m.CriadoEm < ate
                            select new { m.Quantidade, p.Unidade, l.Custo }).ToListAsync();
        await instante.CommitAsync();
        return new(porDia, [.. produtos.OrderBy(p => p.Percentual ?? decimal.MinValue).ThenBy(p => p.Produto)],
            baixas.Sum(b => Medida.Valor(-b.Quantidade, b.Unidade, b.Custo)));
    }

    private async Task<(DateOnly Hoje, IQueryable<Venda> Vendas)> VendasDesdeAsync(int dias)
    {
        var hoje = await loja.HojeAsync();
        var (desde, ate) = await loja.PeriodoAsync(hoje.AddDays(1 - dias), hoje);
        return (hoje, db.Vendas.Where(v => v.EstornadaEm == null && v.CriadaEm >= desde && v.CriadaEm < ate));
    }
}
