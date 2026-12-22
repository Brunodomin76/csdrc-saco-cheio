using System.Net;
using System.Text.RegularExpressions;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LojaRacao.Testes;

/// <summary>Regras E1 a E7, direto nos serviços e contra o PostgreSQL.</summary>
public class EstoqueTestes(Site site) : IClassFixture<Site>
{
    private const string Motivo = "Embalagem rasgada no transporte";

    private Task<T> Estoque<T>(Conta c, Func<ServicoDeEstoque, Task<T>> acao) =>
        site.NaLoja(c.LojaId, s => acao(s.GetRequiredService<ServicoDeEstoque>()), c.Id);

    private Task<DateOnly> Hoje(Conta c) => site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDaLoja>().HojeAsync());

    private Task<long> CriarProduto(Conta c, string unidade = Unidades.Unidade, decimal minimo = 0, decimal? pesoKg = null, long? granel = null) =>
        site.NaLoja(c.LojaId, async s =>
        {
            var nome = Site.Unico("Produto ");
            var r = await s.GetRequiredService<ServicoDeProdutos>().CriarAsync(new(nome, "Cães", unidade, 10m, minimo, pesoKg, granel, true));
            Assert.Null(r.Erro);
            return await s.GetRequiredService<LojaContexto>().Produtos.Where(p => p.Nome == nome).Select(p => p.Id).SingleAsync();
        }, c.Id);

    private async Task<Resultado?> Entrar(Conta c, long produto, decimal quantidade, string lote = "A", int dias = 30, decimal custo = 5m)
    {
        var validade = (await Hoje(c)).AddDays(dias);
        return await Estoque(c, e => e.RegistrarEntradaAsync(produto, quantidade, custo, lote, validade));
    }

    private async Task EntrarOk(Conta c, long produto, decimal quantidade, string lote = "A", int dias = 30, decimal custo = 5m) =>
        Assert.Null((await Entrar(c, produto, quantidade, lote, dias, custo))!.Erro);

    private Task<List<Lote>> Lotes(Conta c, long produto) => site.NoBanco(c.LojaId,
        db => db.Lotes.AsNoTracking().Where(l => l.ProdutoId == produto).OrderBy(l => l.Validade).ThenBy(l => l.Id).ToListAsync());

    /// <summary>Muda a validade direto no banco, para simular a passagem do tempo.</summary>
    private async Task Vencer(Conta c, long lote, int dias)
    {
        var data = (await Hoje(c)).AddDays(dias);
        await site.NoBanco(c.LojaId, db => db.Lotes.Where(l => l.Id == lote).ExecuteUpdateAsync(s => s.SetProperty(l => l.Validade, data)));
    }

    /// <summary>A saída de estoque de uma venda, sem o resto dela.</summary>
    private Task<Resultado?> Vender(Conta c, long produto, int quantidade) => site.NaLoja(c.LojaId, async s =>
    {
        var estoque = s.GetRequiredService<ServicoDeEstoque>();
        var hoje = await s.GetRequiredService<ServicoDaLoja>().HojeAsync();
        return await s.GetRequiredService<LojaContexto>().EmTransacaoAsync(async () =>
            estoque.Consumir(await estoque.BloquearLotesAsync(produto), quantidade, hoje, TiposDeMovimento.Venda) is null
                ? Resultado.Falha("Sem estoque.")
                : Resultado.Sucesso);
    }, c.Id);

    /// <summary>Aceite da etapa: o saldo de cada lote é igual à soma dos seus movimentos.</summary>
    private Task ConferirSaldos(Conta c) => site.NoBanco(c.LojaId, async db =>
    {
        var lotes = await db.Lotes.Select(l => new
        {
            l.Saldo, Soma = db.MovimentosDeEstoque.Where(m => m.LoteId == l.Id).Sum(m => m.Quantidade),
        }).ToListAsync();
        Assert.NotEmpty(lotes);
        Assert.All(lotes, l => Assert.Equal(l.Soma, l.Saldo));
        return true;
    });

    [Fact]
    public async Task T1_Venda_tira_do_lote_que_vence_antes()
    {
        var c = await site.CriarLoja();
        var p = await CriarProduto(c);
        await EntrarOk(c, p, 9, "B", 60);
        await EntrarOk(c, p, 4, "A", 30);

        Assert.True((await Vender(c, p, 5))!.Ok);
        Assert.Equal([("A", 0), ("B", 8)], (await Lotes(c, p)).Select(l => (l.Codigo, l.Saldo)));

        Assert.False((await Vender(c, p, 9))!.Ok);
        Assert.Equal([0, 8], (await Lotes(c, p)).Select(l => l.Saldo));
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task Empate_de_validade_sai_do_lote_mais_antigo()
    {
        var c = await site.CriarLoja();
        var p = await CriarProduto(c);
        await EntrarOk(c, p, 2, "Z");
        await EntrarOk(c, p, 2, "A");
        await Vender(c, p, 1);
        Assert.Equal([("Z", 1), ("A", 2)], (await Lotes(c, p)).Select(l => (l.Codigo, l.Saldo)));
    }

    [Theory]
    [InlineData(-1, 0, false)]
    [InlineData(0, 3, true)]
    public async Task T2_Lote_vale_ate_o_proprio_dia_da_validade(int dias, int disponivel, bool vende)
    {
        var c = await site.CriarLoja();
        var p = await CriarProduto(c);
        await EntrarOk(c, p, 3);
        await Vencer(c, (await Lotes(c, p)).Single().Id, dias);

        var item = (await Estoque(c, e => e.ListarAsync())).Single();
        Assert.Equal(disponivel, item.Disponivel);
        Assert.Equal(!vende, Assert.Single(item.Lotes).Vencido);
        Assert.Equal(vende, (await Vender(c, p, 1))!.Ok);
    }

    [Fact]
    public async Task T3_Abrir_saco_passa_o_peso_para_o_granel()
    {
        var c = await site.CriarLoja();
        var granel = await CriarProduto(c, Unidades.Quilo);
        var saco = await CriarProduto(c, pesoKg: 15, granel: granel);
        await EntrarOk(c, saco, 2, "NOVO", 90, 94m);
        await EntrarOk(c, saco, 1, "VELHO", 20, 94m);

        Assert.Null((await Estoque(c, e => e.AbrirSacoAsync(saco)))!.Erro);
        Assert.Equal([("VELHO", 0), ("NOVO", 2)], (await Lotes(c, saco)).Select(l => (l.Codigo, l.Saldo)));
        var aberto = Assert.Single(await Lotes(c, granel));
        Assert.Equal(("VELHO", 15_000, 6.27m, (await Hoje(c)).AddDays(20)), (aberto.Codigo, aberto.Saldo, aberto.Custo, aberto.Validade));

        // Dois sacos do mesmo lote se somam no granel.
        for (var i = 0; i < 2; i++) await Estoque(c, e => e.AbrirSacoAsync(saco));
        Assert.Equal([15_000, 30_000], (await Lotes(c, granel)).Select(l => l.Saldo));

        Assert.Equal("Não há saco fechado dentro da validade.", (await Estoque(c, e => e.AbrirSacoAsync(saco)))!.Erro);
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task Abrir_saco_recusa_vencido_sem_ligacao_e_validade_diferente_no_granel()
    {
        var c = await site.CriarLoja();
        var granel = await CriarProduto(c, Unidades.Quilo);
        var saco = await CriarProduto(c, pesoKg: 10, granel: granel);
        var solto = await CriarProduto(c, pesoKg: 10);
        await EntrarOk(c, solto, 1);
        Assert.False((await Estoque(c, e => e.AbrirSacoAsync(solto)))!.Ok);

        await EntrarOk(c, saco, 1, "L1", 30);
        await EntrarOk(c, granel, 1, "L1", 40);
        Assert.Contains("já existe no granel", (await Estoque(c, e => e.AbrirSacoAsync(saco)))!.Erro);

        await Vencer(c, (await Lotes(c, saco)).Single().Id, -1);
        Assert.False((await Estoque(c, e => e.AbrirSacoAsync(saco)))!.Ok);
        Assert.Equal(1, (await Lotes(c, saco)).Single().Saldo);
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task T4_Baixa_exige_justificativa_de_10_caracteres()
    {
        var c = await site.CriarLoja();
        var p = await CriarProduto(c);
        await EntrarOk(c, p, 4, custo: 8.10m);
        var lote = (await Lotes(c, p)).Single().Id;

        foreach (var curta in new[] { "curto", "123456789", "   curto      " })
            Assert.False((await Estoque(c, e => e.DarBaixaAsync(lote, 4, curta)))!.Ok);
        Assert.False((await Estoque(c, e => e.DarBaixaAsync(lote, 5, Motivo)))!.Ok);
        Assert.False((await Estoque(c, e => e.DarBaixaAsync(lote, 0, Motivo)))!.Ok);
        Assert.False((await Estoque(c, e => e.DarBaixaAsync(lote, 1.5m, Motivo)))!.Ok);
        Assert.Equal(4, (await Lotes(c, p)).Single().Saldo);

        Assert.True((await Estoque(c, e => e.DarBaixaAsync(lote, 3, Motivo)))!.Ok);
        Assert.Equal(1, (await Lotes(c, p)).Single().Saldo);
        await ConferirSaldos(c);

        var registro = await site.NoBanco(c.LojaId, db => db.Auditoria.OrderByDescending(a => a.Id).FirstAsync());
        Assert.Equal(("Deu baixa", Motivo, c.Id), (registro.Acao, registro.Justificativa, registro.UsuarioId!.Value));
        Assert.Contains("24.30", registro.Depois);
    }

    [Fact]
    public async Task Entrada_confere_quantidade_custo_lote_e_validade()
    {
        var c = await site.CriarLoja();
        var un = await CriarProduto(c);
        var kg = await CriarProduto(c, Unidades.Quilo);
        Assert.False((await Entrar(c, un, 1.5m))!.Ok);
        Assert.False((await Entrar(c, un, 0))!.Ok);
        Assert.False((await Entrar(c, un, -1))!.Ok);
        Assert.False((await Entrar(c, un, 100_001))!.Ok);
        Assert.False((await Entrar(c, kg, 1.0005m))!.Ok);
        Assert.False((await Entrar(c, un, 1, custo: -1))!.Ok);
        Assert.False((await Entrar(c, un, 1, custo: 1.005m))!.Ok);
        Assert.False((await Entrar(c, un, 1, lote: "  "))!.Ok);
        Assert.False((await Entrar(c, un, 1, dias: 0))!.Ok);
        Assert.Null(await Entrar(c, 0, 1));
        Assert.Equal(0, await site.NoBanco(c.LojaId, db => db.Lotes.CountAsync()));

        await EntrarOk(c, kg, 8.4m);
        Assert.Equal(8_400, (await Lotes(c, kg)).Single().Saldo);
    }

    [Fact]
    public async Task Mesmo_lote_tem_uma_validade_e_custo_diferente_vira_outro_registro()
    {
        var c = await site.CriarLoja();
        var p = await CriarProduto(c);
        await EntrarOk(c, p, 1, "a1", 30, 5m);
        await EntrarOk(c, p, 2, " A1 ", 30, 5m);
        await EntrarOk(c, p, 4, "A1", 30, 6m);
        Assert.Contains("já existe com validade", (await Entrar(c, p, 1, "A1", 31))!.Erro);
        Assert.Equal([("A1", 3, 5m), ("A1", 4, 6m)], (await Lotes(c, p)).Select(l => (l.Codigo, l.Saldo, l.Custo)));

        await EntrarOk(c, await CriarProduto(c), 1, "A1", 31);
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task Entradas_simultaneas_nao_criam_duas_validades_nem_perdem_quantidade()
    {
        var c = await site.CriarLoja();
        var p = await CriarProduto(c);
        var validades = await Task.WhenAll(Entrar(c, p, 1, "X", 30), Entrar(c, p, 1, "X", 40));
        Assert.Single(validades, r => r!.Ok);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => EntrarOk(c, p, 1, "Y", 50)));
        Assert.Equal(8, (await Lotes(c, p)).Single(l => l.Codigo == "Y").Saldo);
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task Ultimo_saco_disputado_sai_uma_vez_so()
    {
        var c = await site.CriarLoja();
        var granel = await CriarProduto(c, Unidades.Quilo);
        var saco = await CriarProduto(c, pesoKg: 15, granel: granel);
        await EntrarOk(c, saco, 1);

        var juntos = await Task.WhenAll(
            Estoque(c, e => e.AbrirSacoAsync(saco)), Vender(c, saco, 1), Estoque(c, e => e.AbrirSacoAsync(saco)), Vender(c, saco, 1));
        Assert.Single(juntos, r => r!.Ok);
        Assert.Equal(0, (await Lotes(c, saco)).Single().Saldo);
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task Operacoes_misturadas_ao_mesmo_tempo_mantem_saldo_igual_aos_movimentos()
    {
        var c = await site.CriarLoja();
        var granel = await CriarProduto(c, Unidades.Quilo);
        var saco = await CriarProduto(c, pesoKg: 10, granel: granel);
        await EntrarOk(c, saco, 20);
        var lote = (await Lotes(c, saco)).Single().Id;

        var tudo = await Task.WhenAll(Enumerable.Range(0, 5).SelectMany(_ => new[]
        {
            Estoque(c, e => e.AbrirSacoAsync(saco)), Vender(c, saco, 1),
            Estoque(c, e => e.DarBaixaAsync(lote, 1, Motivo)), Entrar(c, saco, 1),
        }));
        Assert.All(tudo, r => Assert.Null(r!.Erro));
        Assert.Equal(10, (await Lotes(c, saco)).Single().Saldo);
        Assert.Equal(50_000, (await Lotes(c, granel)).Single().Saldo);
        await ConferirSaldos(c);
    }

    [Fact]
    public async Task Travamento_mutuo_repete_a_operacao_ate_3_vezes()
    {
        var c = await site.CriarLoja();
        var vezes = 0;
        Task<Resultado?> Operar(int falhas) => site.NoBanco(c.LojaId, db => db.EmTransacaoAsync(async () =>
        {
            if (++vezes <= falhas) await db.Database.ExecuteSqlRawAsync("DO $$ BEGIN RAISE EXCEPTION 'teste' USING ERRCODE = '40P01'; END $$");
            return Resultado.Sucesso;
        }));

        Assert.True((await Operar(2))!.Ok);
        Assert.Equal(3, vezes);
        vezes = 0;
        await Assert.ThrowsAnyAsync<Exception>(() => Operar(3));
        Assert.Equal(3, vezes);
    }

    [Theory]
    [InlineData(1000, "kg", "1 kg")]
    [InlineData(8400, "kg", "8,4 kg")]
    [InlineData(1234567, "kg", "1.234,567 kg")]
    [InlineData(0, "kg", "0 kg")]
    [InlineData(4, "un", "4 un.")]
    public void Escreve_a_quantidade_como_a_pessoa_le(int guardado, string unidade, string texto)
    {
        System.Globalization.CultureInfo.CurrentCulture = new("pt-BR");
        Assert.Equal(texto, Medida.Texto(guardado, unidade));
    }

    [Fact]
    public void Arredonda_o_centavo_para_cima_no_meio() =>
        Assert.Equal((0.13m, 6.27m), (Medida.Valor(1, Unidades.Unidade, 0.125m), ServicoDeEstoque.CustoPorQuilo(94m, 15_000)));
}

/// <summary>As telas do estoque: cargo, loja e o que cada um pode ver.</summary>
public class TelasDeEstoqueTestes(Site site) : IClassFixture<Site>
{
    private const string Novo = "/estoque/produtos/novo";

    private static (string, string)[] Campos(string nome, string unidade = "un", string preco = "129,90", string peso = "", string granel = "") =>
        [("Nome", nome), ("Categoria", "caes"), ("Unidade", unidade), ("Preco", preco), ("Minimo", "6"), ("PesoKg", peso), ("GranelId", granel), ("Ativo", "true")];

    private async Task<long> Cadastrar(Navegador gerente, Conta c, string unidade = "un", string peso = "", string granel = "")
    {
        var nome = Site.Unico("Ração ");
        var r = await gerente.Post(Novo, null, Campos(nome, unidade, peso: peso, granel: granel));
        Assert.True(r.StatusCode == HttpStatusCode.Redirect, WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        return await site.NoBanco(c.LojaId, db => db.Produtos.Where(p => p.Nome == nome).Select(p => p.Id).SingleAsync());
    }

    private static Task<HttpResponseMessage> Entrada(Navegador n, long produto, string custo = "94,37") => n.Post("/estoque/entrada", null,
        ("ProdutoId", $"{produto}"), ("Quantidade", "4"), ("Custo", custo), ("Lote", "A114"), ("Validade", $"{DateTime.UtcNow.AddDays(38):yyyy-MM-dd}"));

    private Task<Lote> Lote(Conta c, long produto) =>
        site.NoBanco(c.LojaId, db => db.Lotes.AsNoTracking().SingleAsync(l => l.ProdutoId == produto));

    private static async Task<string> QuantidadeSugerida(Navegador n, string endereco)
    {
        var campo = Regex.Match(await n.Html(endereco), "<input[^>]*name=\"Quantidade\"[^>]*>").Value;
        Assert.NotEmpty(campo);
        return Regex.Match(campo, "value=\"([^\"]*)\"").Groups[1].Value;
    }

    [Fact]
    public async Task Caminho_completo_pelas_telas()
    {
        var (gerente, g) = await site.Entrar(Cargos.Gerencia);
        var (balcao, _) = await site.Entrar(Cargos.Balcao, g.LojaId);
        var granel = await Cadastrar(gerente, g, "kg");
        var saco = await Cadastrar(gerente, g, peso: "15", granel: $"{granel}");

        Assert.Equal("/estoque", (await Entrada(balcao, saco)).Headers.Location!.ToString());
        Assert.Contains("lote A114", await balcao.Html($"/estoque/abrir/{saco}"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/estoque", (await balcao.Post($"/estoque/abrir/{saco}")).Headers.Location!.ToString());
        Assert.Contains("15 kg", await balcao.Html("/estoque"));

        var lote = await Lote(g, saco);
        var baixa = $"/estoque/baixa/{lote.Id}";
        Assert.Equal("", await QuantidadeSugerida(balcao, baixa));
        await site.NoBanco(g.LojaId, db => db.Lotes.Where(l => l.Id == lote.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Validade, new DateOnly(2020, 1, 1))));
        Assert.Equal("3", await QuantidadeSugerida(balcao, baixa));
        Assert.Equal(HttpStatusCode.OK, (await balcao.Post(baixa, null, ("Quantidade", "1"), ("Justificativa", "curto"))).StatusCode);
        Assert.Equal("/estoque", (await balcao.Post(baixa, null, ("Quantidade", "3"), ("Justificativa", "Saco rasgado no fundo"))).Headers.Location!.ToString());
        Assert.Equal(0, (await Lote(g, saco)).Saldo);
        Assert.Equal(HttpStatusCode.NotFound, (await balcao.Get(baixa)).StatusCode);
    }

    [Fact]
    public async Task Balcao_nao_recebe_custo_em_nenhuma_tela()
    {
        var (gerente, g) = await site.Entrar(Cargos.Gerencia);
        var (balcao, _) = await site.Entrar(Cargos.Balcao, g.LojaId);
        var granel = await Cadastrar(gerente, g, "kg");
        var saco = await Cadastrar(gerente, g, peso: "15", granel: $"{granel}");
        await Entrada(gerente, saco);
        var baixa = $"/estoque/baixa/{(await Lote(g, saco)).Id}";

        // 4 × 94,37 = 377,48
        Assert.Contains("377,48", await gerente.Html(baixa));
        foreach (var tela in new[] { "/estoque", "/estoque?todos=true", "/estoque/entrada", $"/estoque/abrir/{saco}", baixa })
            Assert.DoesNotMatch("94[,.]37|377[,.]48", await balcao.Html(tela));
        var recusa = await balcao.Post(baixa, null, ("Quantidade", "1"), ("Justificativa", "curto"));
        Assert.DoesNotMatch("94[,.]37|377[,.]48", await recusa.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task T14_Produto_e_lote_de_outra_loja_respondem_404_e_nada_muda()
    {
        var (dono, a) = await site.Entrar(Cargos.Gerencia);
        var granel = await Cadastrar(dono, a, "kg");
        var produto = await Cadastrar(dono, a, peso: "15", granel: $"{granel}");
        await Entrada(dono, produto);
        var lote = await Lote(a, produto);

        var (gerente, b) = await site.Entrar(Cargos.Gerencia);
        await Cadastrar(gerente, b);
        string[] enderecos = [$"/estoque/produtos/{produto}", $"/estoque/abrir/{produto}", $"/estoque/baixa/{lote.Id}"];
        foreach (var endereco in enderecos)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await gerente.Get(endereco)).StatusCode);
            var envio = await gerente.Post("/estoque", endereco, [.. Campos("Invadido"), ("Quantidade", "1"), ("Justificativa", "justificativa longa")]);
            Assert.Equal(HttpStatusCode.NotFound, envio.StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Entrada(gerente, produto)).StatusCode);

        // Nem como destino do granel.
        await Navegador.RecusadoComMensagem(await gerente.Post(Novo, null, Campos("Ligado", peso: "15", granel: $"{granel}")));

        var depois = await Lote(a, produto);
        Assert.Equal(4, depois.Saldo);
        Assert.DoesNotContain("Invadido", await dono.Html("/estoque"));
        Assert.DoesNotContain("A114", await gerente.Html("/estoque"));
    }

    [Theory]
    [InlineData("", "un", "10", "")]
    [InlineData("Nome", "cx", "10", "")]
    [InlineData("Nome", "un", "0", "")]
    [InlineData("Nome", "un", "10,005", "")]
    [InlineData("Nome", "un", "10.50", "")]
    [InlineData("Nome", "un", "10", "0")]
    [InlineData("Nome", "un", "10", "0,0005")]
    public async Task Cadastro_invalido_e_recusado(string nome, string unidade, string preco, string peso)
    {
        var (gerente, g) = await site.Entrar(Cargos.Gerencia);
        await Navegador.RecusadoComMensagem(await gerente.Post(Novo, null, Campos(nome, unidade, preco, peso)));
        Assert.Equal(0, await site.NoBanco(g.LojaId, db => db.Produtos.CountAsync()));
    }

    [Fact]
    public async Task Edicao_mantem_unidade_e_casas_do_peso_audita_e_desativa()
    {
        var (gerente, g) = await site.Entrar(Cargos.Gerencia);
        var id = await Cadastrar(gerente, g, peso: "0,085");
        var endereco = $"/estoque/produtos/{id}";
        Assert.Contains("value=\"0,085\"", await gerente.Html(endereco));

        var campos = Campos("Sachê", "kg", "3,50", "0,085");
        campos[^1] = ("Ativo", "false");
        Assert.Equal("/estoque", (await gerente.Post(endereco, null, campos)).Headers.Location!.ToString());

        var p = await site.NoBanco(g.LojaId, db => db.Produtos.AsNoTracking().SingleAsync());
        Assert.Equal(("Sachê", "un", 3.50m, 85, "Cães", false), (p.Nome, p.Unidade, p.Preco, p.PesoG!.Value, p.Categoria, p.Ativo));
        var registro = await site.NoBanco(g.LojaId, db => db.Auditoria.OrderByDescending(a => a.Id).FirstAsync());
        Assert.Equal("Alterou produto", registro.Acao);
        Assert.Contains("129.90", registro.Antes);
        Assert.Contains("3.50", registro.Depois);

        await gerente.Html("/estoque"); // mostra e apaga o aviso de salvo, que cita o nome
        Assert.DoesNotContain("Sachê", await gerente.Html("/estoque"));
        Assert.Contains("Sachê", await gerente.Html("/estoque?todos=true"));
        Assert.Contains("desativado", WebUtility.HtmlDecode(await (await Entrada(gerente, id)).Content.ReadAsStringAsync()));
    }
}
