using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LojaRacao.Testes;

/// <summary>O que os testes de venda e de caixa usam para montar uma loja pronta para vender.</summary>
public abstract class ComVendas(Site site) : IClassFixture<Site>
{
    protected const string Motivo = "Cliente devolveu o produto fechado";
    protected Site Site => site;

    protected Task<T> Caixa<T>(Conta c, Func<ServicoDeCaixa, Task<T>> acao) =>
        site.NaLoja(c.LojaId, s => acao(s.GetRequiredService<ServicoDeCaixa>()), c.Id);

    protected Task<T> Vendas<T>(Conta c, Func<ServicoDeVendas, Task<T>> acao) =>
        site.NaLoja(c.LojaId, s => acao(s.GetRequiredService<ServicoDeVendas>()), c.Id);

    protected async Task<Conta> LojaAberta(decimal troco = 0)
    {
        var c = await site.CriarLoja();
        Assert.Null((await Caixa(c, x => x.AbrirAsync(troco))).Erro);
        return c;
    }

    protected Task<long> Produto(Conta c, decimal preco, decimal quantidade, string unidade = Unidades.Unidade, decimal custo = 5m) =>
        site.NaLoja(c.LojaId, async s =>
        {
            var nome = Site.Unico("Produto ");
            Assert.Null((await s.GetRequiredService<ServicoDeProdutos>().CriarAsync(new(nome, "Cães", unidade, preco, 0, null, null, true))).Erro);
            var id = await s.GetRequiredService<LojaContexto>().Produtos.Where(p => p.Nome == nome).Select(p => p.Id).SingleAsync();
            if (quantidade > 0) await Entrada(c, id, quantidade, "A", 30, custo);
            return id;
        }, c.Id);

    protected Task Entrada(Conta c, long produto, decimal quantidade, string lote, int dias, decimal custo) => site.NaLoja(c.LojaId, async s =>
    {
        var validade = (await s.GetRequiredService<ServicoDaLoja>().HojeAsync()).AddDays(dias);
        Assert.Null((await s.GetRequiredService<ServicoDeEstoque>().RegistrarEntradaAsync(produto, quantidade, custo, lote, validade))!.Erro);
        return true;
    }, c.Id);

    protected Task<(VendaConcluida? Venda, string? Erro)> Vender(
        Conta c, ItemPedido item, string meio = Meios.Dinheiro, decimal desconto = 0, bool gerencia = false, Guid? chave = null) =>
        Vendas(c, v => v.ConcluirAsync(new(chave ?? Guid.NewGuid(), [item], desconto, meio), gerencia));

    protected async Task<VendaConcluida> VenderOk(
        Conta c, ItemPedido item, string meio = Meios.Dinheiro, decimal desconto = 0, bool gerencia = false)
    {
        var (venda, erro) = await Vender(c, item, meio, desconto, gerencia);
        Assert.Null(erro);
        return venda!;
    }

    protected Task<int> Saldo(Conta c, long produto) =>
        site.NoBanco(c.LojaId, db => db.Lotes.Where(l => l.ProdutoId == produto).SumAsync(l => l.Saldo));

    protected async Task<decimal> Esperado(Conta c) => (await Caixa(c, x => x.ObterAsync()))!.Esperado;

    /// <summary>Nada pode sobrar pela metade: estoque e caixa contam a mesma história que as vendas.</summary>
    protected Task Conferir(Conta c) => site.NoBanco(c.LojaId, async db =>
    {
        var lotes = await db.Lotes.Select(l => new { l.Saldo, Soma = db.MovimentosDeEstoque.Where(m => m.LoteId == l.Id).Sum(m => m.Quantidade) }).ToListAsync();
        Assert.All(lotes, l => Assert.Equal(l.Soma, l.Saldo));
        foreach (var v in await db.Vendas.Include(v => v.Itens).AsNoTracking().ToListAsync())
        {
            Assert.Equal(v.Total, v.Itens.Sum(i => i.Total) - v.Desconto);
            var recebida = v.Pagamento switch
            {
                Pagamentos.Fiado => await db.Contas.AnyAsync(x => x.VendaId == v.Id && x.QuitadaEm != null),
                Pagamentos.NaEntrega => await db.Entregas.AnyAsync(x => x.VendaId == v.Id && x.Status == PassosDaEntrega.Entregue),
                _ => true,
            };
            Assert.Equal(v.EstornadaEm is null && recebida ? v.Total : 0, await db.MovimentosDeCaixa.Where(m => m.VendaId == v.Id).SumAsync(m => m.Valor));
            foreach (var i in v.Itens)
                Assert.Equal(v.EstornadaEm is null ? -i.Quantidade : 0,
                    await db.MovimentosDeEstoque.Where(m => m.VendaItemId == i.Id).SumAsync(m => m.Quantidade));
        }
        return true;
    });
}

/// <summary>Regras V1 a V8, direto nos serviços e contra o PostgreSQL.</summary>
public class VendasTestes(Site site) : ComVendas(site)
{
    [Fact]
    public async Task T5_Granel_por_valor_calcula_o_peso()
    {
        var c = await LojaAberta();
        var racao = await Produto(c, 11.50m, 10, Unidades.Quilo);
        var venda = await VenderOk(c, new(racao, null, 20m));
        var item = Assert.Single((await Vendas(c, v => v.ObterAsync(venda.Id)))!.Itens);
        Assert.Equal((20.00m, 1_739, 20.00m), (venda.Total, item.Quantidade, item.Total));
        Assert.Equal(10_000 - 1_739, await Saldo(c, racao));
        await Conferir(c);
    }

    [Fact]
    public async Task Granel_por_peso_calcula_o_valor()
    {
        var c = await LojaAberta();
        var racao = await Produto(c, 11.50m, 10, Unidades.Quilo);
        Assert.Equal(8.63m, (await VenderOk(c, new(racao, 750))).Total); // 8,625 arredonda para cima
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(null, null)]
    [InlineData(null, 10)] // unidade não se vende por valor
    [InlineData(1, 10)]
    public async Task V2_Quantidade_invalida_e_recusada(int? quantidade, int? valor)
    {
        var c = await LojaAberta();
        var p = await Produto(c, 10m, 5);
        Assert.Contains("Confira a quantidade", (await Vender(c, new(p, quantidade, valor))).Erro);
        Assert.Equal(5, await Saldo(c, p));
    }

    [Fact]
    public async Task V1_Sem_caixa_aberto_nao_vende()
    {
        var c = await Site.CriarLoja();
        var p = await Produto(c, 10m, 5);
        Assert.Equal(ServicoDeCaixa.Fechado, (await Vender(c, new(p, 1))).Erro);
        Assert.Equal(5, await Saldo(c, p));
    }

    [Fact]
    public async Task T6_Limite_de_desconto_do_balcao()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 100m, 5);
        Assert.Equal(95m, (await VenderOk(c, new(p, 1), desconto: 5m)).Total);
        Assert.Contains("precisa da Gerência", (await Vender(c, new(p, 1), desconto: 5.01m)).Erro);
        Assert.Equal(94.99m, (await VenderOk(c, new(p, 1), desconto: 5.01m, gerencia: true)).Total);
        Assert.Contains("não pode passar", (await Vender(c, new(p, 1), desconto: 100.01m, gerencia: true)).Erro);
        Assert.NotNull((await Vender(c, new(p, 1), desconto: -1m, gerencia: true)).Erro);
        Assert.Equal(0m, (await VenderOk(c, new(p, 1), desconto: 100m, gerencia: true)).Total);
        Assert.Equal(2, await Saldo(c, p));
        await Conferir(c);
    }

    [Fact]
    public async Task V5_Item_guarda_preco_e_custo_dos_lotes_consumidos()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 10m, 2, custo: 4m);
        await Entrada(c, p, 5, "B", 60, 6m);
        var venda = await VenderOk(c, new(p, 3));
        await Site.NoBanco(c.LojaId, db => db.Produtos.Where(x => x.Id == p).ExecuteUpdateAsync(s => s.SetProperty(x => x.Preco, 99m)));

        var item = await Site.NoBanco(c.LojaId, db => db.ItensDeVenda.SingleAsync(i => i.VendaId == venda.Id));
        Assert.Equal((10m, 30m, 14m), (item.Preco, item.Total, item.CustoTotal));
    }

    [Fact]
    public async Task V6_Falta_de_estoque_em_um_item_desfaz_a_venda_inteira()
    {
        var c = await LojaAberta();
        var (tem, falta) = (await Produto(c, 10m, 5), await Produto(c, 10m, 1));
        var (venda, erro) = await Vendas(c, v => v.ConcluirAsync(new(Guid.NewGuid(), [new(tem, 2), new(falta, 2)], 0, Meios.Pix), false));
        Assert.Null(venda);
        Assert.Contains("Só há 1 un.", erro);
        Assert.Equal((5, 1, 0m), (await Saldo(c, tem), await Saldo(c, falta), await Esperado(c)));
        Assert.Equal(0, await Site.NoBanco(c.LojaId, db => db.Vendas.CountAsync()));
    }

    [Fact]
    public async Task Mesmo_produto_em_duas_linhas_soma_na_conferencia_do_saldo()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 10m, 1, Unidades.Quilo);
        Task<(VendaConcluida?, string?)> Duas(int a, int b) =>
            Vendas(c, v => v.ConcluirAsync(new(Guid.NewGuid(), [new(p, a), new(p, b)], 0, Meios.Pix), false));
        Assert.NotNull((await Duas(600, 401)).Item2);
        Assert.Null((await Duas(600, 400)).Item2);
        Assert.Equal(0, await Saldo(c, p));
        await Conferir(c);
    }

    [Fact]
    public async Task T8_Mesma_chave_cria_uma_venda_so_mesmo_com_o_caixa_ja_fechado()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 10m, 5);
        var chave = Guid.NewGuid();
        var (primeira, _) = await Vender(c, new(p, 1), chave: chave);
        var (segunda, _) = await Vender(c, new(p, 1), chave: chave);
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        await Caixa(c, x => x.FecharAsync(caixa, 10m));
        var (terceira, erro) = await Vender(c, new(p, 1), chave: chave);

        Assert.Null(erro);
        Assert.False(primeira!.Repetida);
        Assert.Equal([(primeira.Id, true), (primeira.Id, true)], new[] { segunda!, terceira! }.Select(v => (v.Id, v.Repetida)));
        Assert.Equal((4, 1), (await Saldo(c, p), await Site.NoBanco(c.LojaId, db => db.MovimentosDeCaixa.CountAsync())));
    }

    [Fact]
    public async Task Mesma_chave_ao_mesmo_tempo_no_ultimo_saco_devolve_a_mesma_venda()
    {
        var c = await LojaAberta();
        for (var rodada = 1; rodada <= 5; rodada++)
        {
            var p = await Produto(c, 10m, 1);
            var chave = Guid.NewGuid();
            var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Vender(c, new(p, 1), chave: chave)));
            Assert.All(respostas, r => Assert.Null(r.Erro));
            Assert.Single(respostas.Select(r => r.Venda!.Id).Distinct());
            Assert.Single(respostas, r => !r.Venda!.Repetida);
            Assert.Equal((0, rodada * 10m), (await Saldo(c, p), await Esperado(c)));
        }
        await Conferir(c);
    }

    [Fact]
    public async Task T15_Duas_vendas_simultaneas_do_ultimo_saco()
    {
        var c = await LojaAberta();
        for (var rodada = 0; rodada < 5; rodada++)
        {
            var p = await Produto(c, 10m, 1);
            var respostas = await Task.WhenAll(Vender(c, new(p, 1)), Vender(c, new(p, 1)));
            Assert.Single(respostas, r => r.Venda is not null);
            Assert.Contains("Não há mais", Assert.Single(respostas, r => r.Erro is not null).Erro);
            Assert.Equal(0, await Saldo(c, p));
        }
        await Conferir(c);
    }

    [Fact]
    public async Task Vendas_estornos_e_retiradas_ao_mesmo_tempo_fecham_a_conta()
    {
        var c = await LojaAberta(100m);
        var (a, b) = (await Produto(c, 10m, 50), await Produto(c, 7m, 50));
        var antigas = new List<long>();
        for (var i = 0; i < 4; i++) antigas.Add((await VenderOk(c, new(a, 1))).Id);
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;

        // Ordem dos produtos trocada de propósito: quem ordena os bloqueios é o serviço.
        var vendas = Enumerable.Range(0, 12).Select(async i =>
        {
            ItemPedido[] itens = i % 2 == 0 ? [new(a, 1), new(b, 1)] : [new(b, 1), new(a, 1)];
            Assert.Null((await Vendas(c, v => v.ConcluirAsync(new(Guid.NewGuid(), itens, 0, Meios.Dinheiro), false))).Erro);
        });
        var estornos = antigas.Select(async id => Assert.Null((await Vendas(c, v => v.EstornarAsync(id, Motivo)))!.Erro));
        var retiradas = Enumerable.Range(0, 4).Select(async _ => Assert.Null((await Caixa(c, x => x.RetirarAsync(caixa, 5m, "Troco")))!.Erro));
        await Task.WhenAll([.. vendas, .. estornos, .. retiradas]);

        Assert.Equal(100m + 12 * 17m - 4 * 5m, await Esperado(c));
        Assert.Equal((38, 38), (await Saldo(c, a), await Saldo(c, b)));
        await Conferir(c);
    }

    [Fact]
    public async Task V8_Estorno_devolve_aos_lotes_de_origem_e_sai_do_caixa_atual()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 10m, 2);
        await Entrada(c, p, 5, "B", 60, 5m);
        var venda = await VenderOk(c, new(p, 3));
        // O lote de origem pode ter vencido desde a venda.
        await Site.NoBanco(c.LojaId, db => db.Lotes.Where(l => l.Codigo == "A").ExecuteUpdateAsync(s => s.SetProperty(l => l.Validade, new DateOnly(2020, 1, 1))));
        var primeiro = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        await Caixa(c, x => x.FecharAsync(primeiro, 30m));

        Assert.Equal(ServicoDeCaixa.Fechado, (await Vendas(c, v => v.EstornarAsync(venda.Id, Motivo)))!.Erro);
        await Caixa(c, x => x.AbrirAsync(29.99m));
        Assert.Contains("em dinheiro no caixa", (await Vendas(c, v => v.EstornarAsync(venda.Id, Motivo)))!.Erro);
        await VenderOk(c, new(p, 1));
        Assert.Contains("pelo menos 10", (await Vendas(c, v => v.EstornarAsync(venda.Id, "  curto      ")))!.Erro);

        Assert.Null((await Vendas(c, v => v.EstornarAsync(venda.Id, Motivo)))!.Erro);
        Assert.Contains("já foi estornada", (await Vendas(c, v => v.EstornarAsync(venda.Id, Motivo)))!.Erro);
        Assert.Equal(9.99m, await Esperado(c));
        var saldos = await Site.NoBanco(c.LojaId, db => db.Lotes.OrderBy(l => l.Codigo).Select(l => l.Saldo).ToListAsync());
        Assert.Equal([2, 4], saldos);
        Assert.Equal(30m, await Site.NoBanco(c.LojaId, db => db.Caixas.Where(x => x.Id == primeiro).Select(x => x.Esperado!.Value).SingleAsync()));
        Assert.Equal(Motivo, await Site.NoBanco(c.LojaId, db => db.Auditoria.Where(a => a.Acao == "Estornou venda").Select(a => a.Justificativa).SingleAsync()));
        await Conferir(c);
    }

    [Fact]
    public async Task Estornos_simultaneos_da_mesma_venda_devolvem_uma_vez()
    {
        var c = await LojaAberta(100m);
        var p = await Produto(c, 10m, 1);
        var venda = await VenderOk(c, new(p, 1));
        var r = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Vendas(c, v => v.EstornarAsync(venda.Id, Motivo))));
        Assert.Single(r, x => x!.Ok);
        Assert.Equal((1, 100m), (await Saldo(c, p), await Esperado(c)));
        await Conferir(c);
    }

    [Fact]
    public async Task Produto_e_venda_de_outra_loja_nao_existem()
    {
        var (a, b) = (await LojaAberta(), await LojaAberta(50m));
        var p = await Produto(a, 10m, 5);
        var venda = await VenderOk(a, new(p, 1));
        Assert.Contains("não está mais à venda", (await Vender(b, new(p, 1))).Erro);
        Assert.Null(await Vendas(b, v => v.ObterAsync(venda.Id)));
        Assert.Null(await Vendas(b, v => v.EstornarAsync(venda.Id, Motivo)));
        Assert.Equal(4, await Saldo(a, p));
        await Conferir(a);
    }
}

/// <summary>Regras C1 a C4.</summary>
public class CaixaTestes(Site site) : ComVendas(site)
{
    [Fact]
    public async Task T9_Esperado_conta_so_dinheiro()
    {
        var c = await LojaAberta(200m);
        var (a, b) = (await Produto(c, 55.50m, 1), await Produto(c, 79.80m, 1));
        await VenderOk(c, new(a, 1));
        await VenderOk(c, new(b, 1), Meios.Pix);
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        Assert.Null((await Caixa(c, x => x.RetirarAsync(caixa, 50m, "Depósito")))!.Erro);

        var r = (await Caixa(c, x => x.ObterAsync()))!;
        Assert.Equal((205.50m, 79.80m, 0m), (r.Esperado, r.Total(Meios.Pix), r.Total(Meios.Cartao)));
        await Conferir(c);
    }

    [Fact]
    public async Task C1_So_um_caixa_aberto_mesmo_com_aberturas_simultaneas()
    {
        var c = await Site.CriarLoja();
        var r = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Caixa(c, x => x.AbrirAsync(10m))));
        Assert.Single(r, x => x.Ok);
        Assert.All(r.Where(x => !x.Ok), x => Assert.Equal("O caixa já está aberto.", x.Erro));
        Assert.Equal(1, await Site.NoBanco(c.LojaId, db => db.Caixas.CountAsync()));
    }

    [Fact]
    public async Task C3_Retirada_exige_motivo_e_nao_passa_do_dinheiro()
    {
        var c = await LojaAberta(50m);
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        Assert.Contains("motivo", (await Caixa(c, x => x.RetirarAsync(caixa, 10m, "  ")))!.Erro);
        Assert.Contains("50,00", (await Caixa(c, x => x.RetirarAsync(caixa, 50.01m, "Depósito")))!.Erro);
        foreach (var valor in new[] { 0m, -1m, 1.001m })
            Assert.False((await Caixa(c, x => x.RetirarAsync(caixa, valor, "Depósito")))!.Ok);

        // Várias rodadas: numa só, as retiradas podem não se cruzar.
        for (var rodada = 0; rodada < 8; rodada++)
        {
            var juntas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Caixa(c, x => x.RetirarAsync(caixa, 5.01m, "Depósito"))));
            Assert.True(await Esperado(c) >= 0, $"Rodada {rodada}: {juntas.Count(x => x!.Ok)} retiradas aceitas.");
        }
        Assert.Equal(50m - 9 * 5.01m, await Esperado(c));
    }

    [Fact]
    public async Task C4_Fechamento_grava_a_diferenca_e_nao_reabre()
    {
        var c = await LojaAberta(100m);
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        Assert.Null((await Caixa(c, x => x.FecharAsync(caixa, 97.50m)))!.Erro);
        var r = (await Caixa(c, x => x.ObterAsync()))!;
        Assert.Equal((false, 100m, 97.50m, -2.50m), (r.Aberto, r.Esperado, r.Caixa.Contado!.Value, r.Diferenca!.Value));

        // Um formulário que ficou aberto não mexe no caixa fechado nem no seguinte.
        await Caixa(c, x => x.AbrirAsync(10m));
        Assert.Contains("já foi fechado", (await Caixa(c, x => x.FecharAsync(caixa, 0m)))!.Erro);
        Assert.Contains("já foi fechado", (await Caixa(c, x => x.RetirarAsync(caixa, 1m, "Depósito")))!.Erro);
        Assert.Equal(10m, await Esperado(c));
    }

    [Fact]
    public async Task Venda_durante_o_fechamento_entra_no_esperado_ou_e_recusada()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 10m, 20);
        var caixa = (await Caixa(c, x => x.ObterAsync()))!.Caixa.Id;
        var vendas = Enumerable.Range(0, 10).Select(_ => Vender(c, new(p, 1))).ToList();
        var fechamento = Caixa(c, x => x.FecharAsync(caixa, 0m));
        var feitas = (await Task.WhenAll(vendas)).Count(v => v.Venda is not null);
        Assert.Null((await fechamento)!.Erro);
        Assert.Equal((feitas * 10m, 20 - feitas), (await Esperado(c), await Saldo(c, p)));
        await Conferir(c);
    }

    [Fact]
    public async Task Caixa_de_outra_loja_nao_existe()
    {
        var (a, b) = (await LojaAberta(50m), await LojaAberta());
        var caixa = (await Caixa(a, x => x.ObterAsync()))!.Caixa.Id;
        Assert.Null(await Caixa(b, x => x.RetirarAsync(caixa, 1m, "Depósito")));
        Assert.Null(await Caixa(b, x => x.FecharAsync(caixa, 0m)));
        Assert.Equal(50m, await Esperado(a));
    }
}

/// <summary>O mesmo pelas páginas: token, cargo, JSON e mensagens.</summary>
public class TelasDeVendaTestes(Site site) : ComVendas(site)
{
    private static async Task<JsonElement> Json(HttpResponseMessage r, HttpStatusCode esperado)
    {
        Assert.Equal(esperado, r.StatusCode);
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task T7_Preco_enviado_pela_tela_e_ignorado()
    {
        var g = await LojaAberta();
        var p = await Produto(g, 100m, 5);
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, g.LojaId);
        var chave = Guid.NewGuid();
        object Envio(string desconto) => new
        {
            chave, desconto, pagamento = "pix", total = 1, preco = 1, lojaId = 999, passaDoLimite = true,
            itens = new[] { new { produtoId = p, quantidade = 1, preco = 0.01, total = 0.01 } },
        };
        Assert.Contains("Gerência", (await Json(await balcao.PostJson("/vender", Envio("5,01")), HttpStatusCode.BadRequest)).GetProperty("erro").GetString());
        Assert.Equal(95m, (await Json(await balcao.PostJson("/vender", Envio("5,00")), HttpStatusCode.OK)).GetProperty("total").GetDecimal());
        Assert.True((await Json(await balcao.PostJson("/vender", Envio("5,00")), HttpStatusCode.OK)).GetProperty("repetida").GetBoolean());
        Assert.Equal(4, await Saldo(g, p));
    }

    [Theory]
    [InlineData("""{"chave":"x"}""")]
    [InlineData("null")]
    [InlineData("""{"chave":"6f1c1f1e-0000-4000-8000-000000000001","itens":[{"produtoId":1,"quantidade":1.5}],"pagamento":"pix"}""")]
    [InlineData("""{"chave":"6f1c1f1e-0000-4000-8000-000000000001","itens":[],"pagamento":"pix"}""")]
    [InlineData("""{"chave":"6f1c1f1e-0000-4000-8000-000000000001","itens":[{"produtoId":1,"quantidade":1}],"pagamento":"fiado"}""")]
    [InlineData("""{"chave":"6f1c1f1e-0000-4000-8000-000000000001","itens":[{"produtoId":1,"quantidade":1}],"desconto":"1.5","pagamento":"pix"}""")]
    public async Task Envio_malformado_volta_com_mensagem(string corpo)
    {
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, (await LojaAberta()).LojaId);
        Assert.NotEmpty((await Json(await balcao.PostJson("/vender", JsonDocument.Parse(corpo).RootElement), HttpStatusCode.BadRequest))
            .GetProperty("erro").GetString()!);
    }

    [Fact]
    public async Task Envio_sem_token_e_recusado()
    {
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, (await LojaAberta()).LojaId);
        var r = await balcao.Cliente.PostAsync("/vender", new StringContent("{}", null, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.NotEqual("application/json", r.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Caminho_completo_pelas_telas()
    {
        var (gerente, g) = await Site.Entrar(Cargos.Gerencia);
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, g.LojaId);
        var p = await Produto(g, 10m, 3, custo: 7.77m);

        Assert.Contains("O caixa está fechado.", await balcao.Html("/vender"));
        await Navegador.RecusadoComMensagem(await balcao.Post("/caixa", "/caixa?handler=Abrir", ("inicial", "")));
        await Navegador.RecusadoComMensagem(await balcao.Post("/caixa", "/caixa?handler=Abrir", ("inicial", "5.5")));
        Assert.Equal(HttpStatusCode.Redirect, (await balcao.Post("/caixa", "/caixa?handler=Abrir", ("inicial", "20,00"))).StatusCode);
        Assert.DoesNotContain("O caixa está fechado.", await balcao.Html("/vender"));

        var envio = new { chave = Guid.NewGuid(), pagamento = "dinheiro", itens = new[] { new { produtoId = p, quantidade = 2 } } };
        var venda = (await Json(await balcao.PostJson("/vender", envio), HttpStatusCode.OK)).GetProperty("id").GetInt64();
        var recibo = await balcao.Html($"/vendas/{venda}");
        Assert.Contains("Comprovante sem valor fiscal", recibo);
        Assert.DoesNotContain("Estornar", recibo);
        foreach (var pagina in new[] { recibo, await balcao.Html("/vender"), await balcao.Html("/caixa") })
            Assert.DoesNotContain("7,77", pagina);
        Assert.Equal(HttpStatusCode.Forbidden, (await balcao.Post("/caixa", $"/vendas/{venda}", ("justificativa", Motivo))).StatusCode);

        var ir = await balcao.Get($"/caixa?handler=Venda&numero={venda}");
        Assert.Equal((HttpStatusCode.Redirect, $"/vendas/{venda}"), (ir.StatusCode, ir.Headers.Location!.ToString()));
        await Navegador.RecusadoComMensagem(await balcao.Get("/caixa?handler=Venda&numero=abc"));

        await Navegador.RecusadoComMensagem(await gerente.Post($"/vendas/{venda}", null, ("justificativa", "curto")));
        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post($"/vendas/{venda}", null, ("justificativa", Motivo))).StatusCode);
        Assert.Contains("Estornada em", await gerente.Html($"/vendas/{venda}"));
        Assert.Equal(3, await Saldo(g, p));

        var caixa = Regex.Match(await balcao.Html("/caixa"), "name=\"caixaId\" value=\"(\\d+)\"").Groups[1].Value;
        await Navegador.RecusadoComMensagem(await balcao.Post("/caixa", "/caixa?handler=Retirar", ("caixaId", caixa), ("valor", "20,01"), ("motivo", "Depósito")));
        Assert.Equal(HttpStatusCode.Redirect, (await balcao.Post("/caixa", "/caixa?handler=Fechar", ("caixaId", caixa), ("contado", "19,00"))).StatusCode);
        Assert.Contains("diferença de", await balcao.Html("/caixa"));
        await Conferir(g);
    }

    [Fact]
    public async Task Venda_de_outra_loja_responde_404_e_entregador_nao_abre()
    {
        var a = await LojaAberta(50m);
        var venda = await VenderOk(a, new(await Produto(a, 10m, 1), 1));
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia);
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Get($"/vendas/{venda.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Post("/caixa", $"/vendas/{venda.Id}", ("justificativa", Motivo))).StatusCode);
        var (entregador, _) = await Site.Entrar(Cargos.Entregador, a.LojaId);
        Assert.Equal(HttpStatusCode.Forbidden, (await entregador.Get($"/vendas/{venda.Id}")).StatusCode);
        Assert.Equal(60m, await Esperado(a));
    }
}
