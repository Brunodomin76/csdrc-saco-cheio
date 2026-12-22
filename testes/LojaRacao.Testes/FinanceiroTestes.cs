using System.Net;
using LojaRacao.Web.Comandos;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Modulos.Historico;
using LojaRacao.Web.Modulos.Inicio;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace LojaRacao.Testes;

public abstract class ComFinanceiro(Site site) : ComClientes(site)
{
    protected Task<ResultadoDoPeriodo> Resultado(Conta c) =>
        Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDeResultado>().ObterAsync(), c.Id);

    protected Task<T> Contas<T>(Conta c, Func<ServicoDeContas, Task<T>> acao) =>
        Site.NaLoja(c.LojaId, s => acao(s.GetRequiredService<ServicoDeContas>()), c.Id);

    protected Task<List<Pendencia>> Pendencias(Conta c, bool comFinanceiro = true) =>
        Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDoInicio>().PendenciasAsync(comFinanceiro), c.Id);

    protected async Task<long> APagar(Conta c, decimal valor = 100m, int dias = 30, string fornecedor = "Fornecedor de Exemplo")
    {
        var vencimento = (await Hoje(c)).AddDays(dias);
        Assert.Null((await Contas(c, x => x.LancarAsync(new(fornecedor, "Boleto", valor, vencimento)))).Erro);
        return await Site.NoBanco(c.LojaId, db => db.Contas.MaxAsync(x => x.Id));
    }

    protected Task<Resultado?> Baixa(Conta c, long produto, decimal quantidade) => Site.NaLoja(c.LojaId, async s =>
    {
        var lote = await s.GetRequiredService<LojaContexto>().Lotes.Where(l => l.ProdutoId == produto).Select(l => l.Id).FirstAsync();
        return await s.GetRequiredService<ServicoDeEstoque>().DarBaixaAsync(lote, quantidade, "Estragou no depósito");
    }, c.Id);

    protected Task<int> Mudar(Conta c, FormattableString comando) => Site.NoBanco(c.LojaId, db => db.Database.ExecuteSqlAsync(comando));

    protected static string Reais(decimal valor) => valor.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
}

public class ResultadoTestes(Site site) : ComFinanceiro(site)
{
    /// <summary>Aceite da etapa. Os valores foram somados à mão, fora do sistema, a partir das vendas de exemplo.</summary>
    [Fact]
    public async Task Dados_ficticios_batem_com_a_soma_manual()
    {
        Task<Resultado> Carregar(string ambiente) => Site.NaLoja(null,
            s => DadosFicticios.CarregarAsync(s, new HostingEnvironment { EnvironmentName = ambiente }, () => Site.Senha));
        Assert.False((await Carregar(Environments.Production)).Ok);
        Assert.False((await Carregar(Environments.Staging)).Ok);
        Assert.Null((await Carregar(Environments.Development)).Erro);
        Assert.False((await Carregar(Environments.Development)).Ok);

        var pessoa = await Site.NaLoja(null, s => s.GetRequiredService<LojaContexto>().Users.IgnoreQueryFilters()
            .SingleAsync(u => u.UserName == DadosFicticios.Gerente));
        var c = new Conta(pessoa.LojaId, pessoa.Id, pessoa.UserName!);
        var r = await Resultado(c);
        decimal[] porDia = [1043.65m, 698.90m, 1126.95m, 1303.45m, 1969.85m, 721.15m, 988.90m, 753.65m, 1126.95m, 1248.70m, 1848.10m, 493.85m, 1043.65m, 0m];
        Assert.Equal(porDia, r.Dias.Select(d => d.Total));
        Assert.Equal((14367.75m, 10204.17m, 4163.58m), (r.Vendido, r.Custo, r.MargemBruta));
        Assert.Equal((115.20m, 12.30m), (r.Descontos, r.Perdas));
        await Conferir(c);

        var gerente = Site.Abrir();
        await gerente.Entrar(DadosFicticios.Gerente);
        await gerente.LigarDuasEtapas();
        var financeiro = await gerente.Html("/financeiro");
        foreach (var valor in new[] { 14367.75m, 4163.58m, 12.30m }) Assert.Contains($"<span class=\"big\">{Reais(valor)}</span>", financeiro);
        Assert.Contains($"A pagar: {Reais(5_048.70m)}", financeiro); // 1.880 + 342,70 + 726 + 2.100
        Assert.Contains($"A receber: {Reais(216.30m)}", financeiro); // 86,40 + 129,90
        var inicio = await gerente.Html("/");
        Assert.Contains($"{Reais(2_222.70m)} a pagar em até 3 dias", inicio); // 1.880 + 342,70
        Assert.Contains($"{Reais(86.40m)} de fiado atrasado", inicio);
        // Os dois gráficos são o mesmo.
        static string Grafico(string html) => html[html.IndexOf("<div class=\"bars\"")..html.IndexOf("</details>")];
        Assert.Equal(Grafico(financeiro), Grafico(inicio));

        var estoque = await gerente.Html("/estoque");
        Assert.Contains("Campo Forte cães adultos 15 kg", estoque);
        Assert.Contains("venceu em", estoque);
        Assert.DoesNotContain("ANTERIOR", estoque);
        await Site.Abrir().Entrar("entregador.exemplo");
    }

    [Fact]
    public async Task Margem_usa_o_custo_dos_lotes_vendidos_e_fecha_com_o_desconto()
    {
        var c = await LojaAberta();
        var p = await Produto(c, 20m, 1, custo: 8m);
        await Entrada(c, p, 5, "B", 60, 11m);
        var granel = await Produto(c, 11.50m, 10, Unidades.Quilo, custo: 6.27m);
        await VenderOk(c, new(p, 3), desconto: 6m, gerencia: true); // 60 − 6, custo 8 + 22
        await VenderOk(c, new(granel, 1_500)); // 17,25, custo 9,405 → 9,41
        // Mudar o cadastro depois não muda o que já foi vendido.
        await Mudar(c, $"UPDATE produto SET preco = 99 WHERE id = {p}");

        var r = await Resultado(c);
        Assert.Equal((71.25m, 39.41m, 31.84m, 6m), (r.Vendido, r.Custo, r.MargemBruta, r.Descontos));
        Assert.Equal([(1_500L, 17.25m, 9.41m), (3L, 60m, 30m)], r.Produtos.Select(x => (x.Quantidade, x.Vendido, x.Custo)));
        Assert.Equal(r.MargemBruta, r.Produtos.Sum(x => x.Margem) - r.Descontos);
        Assert.Equal((2, 71.25m, 35.63m), (r.Dias[^1].Quantas, r.Dias[^1].Total, r.Dias[^1].Media));
    }

    [Fact]
    public async Task F4_Fiado_conta_uma_vez_no_dia_da_venda_e_estorno_tira()
    {
        var c = await LojaAberta();
        var (cliente, p) = (await Cliente(c, 500m), await Produto(c, 40m, 5, custo: 10m));
        var fiado = await VenderParaOk(c, cliente, p, Pagamentos.Fiado);
        await VenderParaOk(c, cliente, p, Pagamentos.NaEntrega, true);
        Assert.Equal((80m, 20m), ((await Resultado(c)).Vendido, (await Resultado(c)).Custo));
        await Receber(c, cliente, (await ContaDa(c, fiado)).Id);
        Assert.Equal(80m, (await Resultado(c)).Vendido);
        await Vendas(c, v => v.EstornarAsync(fiado, Motivo));
        var r = await Resultado(c);
        Assert.Equal((40m, 10m, 1), (r.Vendido, r.Custo, r.Dias[^1].Quantas));
    }

    [Theory]
    [InlineData("America/Sao_Paulo", 3)]
    [InlineData("America/Rio_Branco", 5)]
    public async Task O_dia_vira_a_meia_noite_da_loja_e_o_periodo_tem_14_dias(string fuso, int atraso)
    {
        var c = await LojaAberta(500m);
        await Mudar(c, $"UPDATE loja SET fuso = {fuso} WHERE id = {c.LojaId}");
        var hoje = await Hoje(c);
        var meiaNoite = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(atraso, 0)), TimeSpan.Zero);
        var p = await Produto(c, 1m, 1_000, custo: 0.5m);
        foreach (var (quantas, quando) in new[]
        {
            (1, meiaNoite), (20, meiaNoite.AddSeconds(-1)), (300, meiaNoite.AddDays(-13)), (4_000, meiaNoite.AddDays(-13).AddSeconds(-1)),
        })
        {
            var venda = (await VenderOk(c, new(p, Math.Min(quantas, 300)))).Id;
            await Mudar(c, $"UPDATE venda SET criada_em = {quando}, total = {(decimal)quantas} WHERE id = {venda}");
        }
        var r = await Resultado(c);
        Assert.Equal(14, r.Dias.Count);
        Assert.Equal((hoje.AddDays(-13), hoje), (r.Dias[0].Dia, r.Dias[^1].Dia));
        Assert.Equal((300m, 20m, 1m, 321m), (r.Dias[0].Total, r.Dias[^2].Total, r.Dias[^1].Total, r.Vendido));
        Assert.Equal(160.50m, r.Custo);
    }

    [Fact]
    public async Task E4_Baixa_entra_como_perda_e_nao_na_margem()
    {
        var c = await LojaAberta();
        var (un, kg) = (await Produto(c, 20m, 5, custo: 7m), await Produto(c, 20m, 5, Unidades.Quilo, 6.27m));
        await Baixa(c, un, 2);
        await Baixa(c, kg, 1.5m);
        var r = await Resultado(c);
        Assert.Equal((23.41m, 0m), (r.Perdas, r.MargemBruta)); // 14 + 9,41
        await Mudar(c, $"UPDATE estoque_mov SET criado_em = now() - interval '15 days' WHERE loja_id = {c.LojaId}");
        Assert.Equal(0m, (await Resultado(c)).Perdas);
    }

    [Fact]
    public async Task Loja_sem_venda_mostra_zero()
    {
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia);
        Assert.Contains("Nada pendente", await gerente.Html("/"));
        Assert.Contains("Nenhuma venda em 14 dias", await gerente.Html("/financeiro"));
    }
}

public class ContasTestes(Site site) : ComFinanceiro(site)
{
    [Fact]
    public async Task Pagar_uma_vez_so_e_sem_mexer_no_caixa()
    {
        var c = await LojaAberta(200m);
        // Várias rodadas: na primeira, a abertura das conexões já espalha os envios.
        for (var rodada = 0; rodada < 8; rodada++)
        {
            var conta = await APagar(c, 10m);
            var r = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Contas(c, x => x.PagarAsync(conta))));
            Assert.Single(r, x => x!.Ok);
        }
        Assert.Equal(200m, await Esperado(c));
        Assert.Equal(8, await Site.NoBanco(c.LojaId, db => db.Auditoria.CountAsync(a => a.Acao == "Pagou conta")));
        // Fica à vista até o fim do dia.
        var pagas = await Contas(c, x => x.ListarAsync(TiposDeConta.Pagar));
        Assert.Equal((8, 0), (pagas.Count, pagas.Count(x => x.Aberta)));
        await Mudar(c, $"UPDATE conta SET quitada_em = now() - interval '1 day' WHERE loja_id = {c.LojaId}");
        Assert.Empty(await Contas(c, x => x.ListarAsync(TiposDeConta.Pagar)));
    }

    [Fact]
    public async Task Pagar_e_receber_nao_se_confundem_nem_passam_de_loja()
    {
        var (c, outra) = (await LojaAberta(), await LojaAberta());
        var (pagar, receber) = (await APagar(c), await CriarDivida(c, await Cliente(c, 100m), 20m));
        Assert.Null(await Contas(c, x => x.PagarAsync(receber)));
        Assert.Null(await Contas(c, x => x.ReceberAsync(null, pagar, Meios.Pix)));
        Assert.Null(await Contas(outra, x => x.PagarAsync(pagar)));
        Assert.Null(await Contas(outra, x => x.ReceberAsync(null, receber, Meios.Pix)));
        Assert.Empty(await Contas(outra, x => x.ListarAsync(TiposDeConta.Pagar)));
        Assert.Null((await Contas(c, x => x.ReceberAsync(null, receber, Meios.Pix)))!.Erro);
        Assert.Equal(20m, (await NoCaixa(c))[Meios.Pix]);
    }

    [Theory]
    [InlineData("", "Boleto", 10, 0)]
    [InlineData("Fulano", " ", 10, 0)]
    [InlineData("Fulano", "Boleto", 0, 0)]
    [InlineData("Fulano", "Boleto", -5, 0)]
    [InlineData("Fulano", "Boleto", 1.999, 0)]
    [InlineData("Fulano", "Boleto", 10, 40_000)]
    [InlineData("Fulano", "Boleto", 10, -40_000)]
    public async Task Conta_com_dado_errado_e_recusada(string fornecedor, string descricao, decimal valor, int dias)
    {
        var c = await Site.CriarLoja();
        var vencimento = (await Hoje(c)).AddDays(dias);
        Assert.False((await Contas(c, x => x.LancarAsync(new(fornecedor, descricao, valor, vencimento)))).Ok);
        Assert.Equal(0, await Site.NoBanco(c.LojaId, db => db.Contas.CountAsync()));
    }

    [Fact]
    public async Task Entrada_lanca_a_conta_junto_ou_nao_grava_nada()
    {
        var c = await Site.CriarLoja();
        var p = await Produto(c, 20m, 0, Unidades.Quilo);
        var hoje = await Hoje(c);
        Task<Resultado?> Comprar(decimal custo, string fornecedor) => Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDeEstoque>()
            .RegistrarEntradaAsync(p, 2.5m, custo, "a1", hoje.AddDays(90), new(fornecedor, hoje.AddDays(28))), c.Id);

        Assert.False((await Comprar(6.27m, " "))!.Ok);
        Assert.False((await Comprar(0m, "Distribuidora"))!.Ok); // conta de zero não existe
        Assert.Equal((0, 0), (await Saldo(c, p), await Site.NoBanco(c.LojaId, db => db.MovimentosDeEstoque.CountAsync())));

        Assert.Null((await Comprar(6.27m, "Distribuidora"))!.Erro);
        var conta = Assert.Single(await Contas(c, x => x.ListarAsync(TiposDeConta.Pagar)));
        Assert.Equal(("Distribuidora", 15.68m, 28), (conta.Quem, conta.Conta.Valor, conta.DiasParaVencer));
        Assert.EndsWith("lote A1", conta.Conta.Descricao);
        Assert.Equal(2_500, await Saldo(c, p));
    }

    [Fact]
    public async Task Pelas_telas_lanca_paga_e_recebe()
    {
        var c = await LojaAberta();
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, c.LojaId);
        await Navegador.RecusadoComMensagem(await gerente.Post("/financeiro/nova-conta", null, ("Fornecedor", "X"), ("Descricao", "Y"), ("Valor", "abc"), ("Vencimento", "2030-01-01")));
        var vencimento = (await Hoje(c)).AddDays(-2).ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post("/financeiro/nova-conta", null,
            ("Fornecedor", "Energia"), ("Descricao", "Conta de luz"), ("Valor", "1.234,56"), ("Vencimento", vencimento))).StatusCode);
        var tela = await gerente.Html("/financeiro");
        Assert.Contains($"A pagar: {Reais(1_234.56m)}", tela);
        Assert.Contains("Atrasada há 2 dias", tela);

        var pagar = (await Site.NoBanco(c.LojaId, db => db.Contas.SingleAsync())).Id.ToString();
        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post("/financeiro", "/financeiro?handler=Pagar", ("contaId", pagar))).StatusCode);
        await Navegador.RecusadoComMensagem(await gerente.Post("/financeiro", "/financeiro?handler=Pagar", ("contaId", pagar)));
        Assert.Contains("Paga hoje", await gerente.Html("/financeiro"));

        var receber = (await CriarDivida(c, await Cliente(c, 100m), 20m)).ToString();
        await Navegador.RecusadoComMensagem(await gerente.Post("/financeiro", "/financeiro?handler=Receber", ("contaId", receber)));
        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post("/financeiro", "/financeiro?handler=Receber", ("contaId", receber), ("meio", "dinheiro"))).StatusCode);
        Assert.Equal(20m, await Esperado(c));

        var alheia = (await APagar(await Site.CriarLoja())).ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Post("/financeiro", "/financeiro?handler=Pagar", ("contaId", alheia))).StatusCode);
    }

    [Fact]
    public async Task Cancelar_tira_a_conta_das_telas_e_guarda_o_motivo()
    {
        var (c, outra) = (await LojaAberta(200m), await LojaAberta());
        var (errada, certa) = (await APagar(c, 999m, 1), await APagar(c, 10m, 1));
        var receber = await CriarDivida(c, await Cliente(c, 100m), 20m);
        Task<Resultado?> Cancelar(Conta quem, long id, string motivo = Motivo) => Contas(quem, x => x.CancelarAsync(id, motivo));

        Assert.False((await Cancelar(c, errada, "  curta    "))!.Ok);
        Assert.Null(await Cancelar(c, receber)); // fiado só sai pelo estorno da venda
        Assert.Null(await Cancelar(outra, errada));
        Assert.Equal(2, (await Contas(c, x => x.ListarAsync(TiposDeConta.Pagar))).Count);

        Assert.Null((await Cancelar(c, errada))!.Erro);
        Assert.False((await Cancelar(c, errada))!.Ok);
        Assert.False((await Contas(c, x => x.PagarAsync(errada)))!.Ok);
        Assert.Equal(certa, Assert.Single(await Contas(c, x => x.ListarAsync(TiposDeConta.Pagar))).Conta.Id);
        Assert.Equal($"{Reais(10m)} a pagar em até 3 dias", Assert.Single(await Pendencias(c), p => p.Titulo.Contains("a pagar")).Titulo);
        Assert.Equal(200m, await Esperado(c));
        var registro = await Site.NoBanco(c.LojaId, db => db.Auditoria.SingleAsync(a => a.Acao == "Cancelou conta a pagar"));
        Assert.Equal((errada, Motivo, c.Id), (registro.EntidadeId, registro.Justificativa, registro.UsuarioId));

        await Contas(c, x => x.PagarAsync(certa));
        Assert.False((await Cancelar(c, certa))!.Ok);
    }

    [Fact]
    public async Task Pagar_e_cancelar_ao_mesmo_tempo_so_um_vale()
    {
        var c = await LojaAberta();
        for (var rodada = 0; rodada < 8; rodada++)
        {
            var conta = await APagar(c);
            var r = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
                Contas(c, x => i % 2 == 0 ? x.PagarAsync(conta) : x.CancelarAsync(conta, Motivo))));
            Assert.Single(r, x => x!.Ok);
        }
        Assert.Equal(0, await Site.NoBanco(c.LojaId, db => db.Contas.CountAsync(x => x.QuitadaEm != null && x.CanceladaEm != null)));
    }

    [Fact]
    public async Task Cancelar_pela_tela()
    {
        var c = await LojaAberta();
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, c.LojaId);
        var tela = $"/financeiro/contas/{await APagar(c, 77m)}/cancelar";
        Assert.Contains($"href=\"{tela}\"", await gerente.Html("/financeiro"));
        await Navegador.RecusadoComMensagem(await gerente.Post(tela, null, ("Justificativa", "")));
        await Navegador.RecusadoComMensagem(await gerente.Post(tela, null, ("Justificativa", "curta")));
        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post(tela, null, ("Justificativa", Motivo))).StatusCode);
        Assert.Contains("Nenhuma conta a pagar", await gerente.Html("/financeiro"));
        Assert.Contains("já foi cancelada", await gerente.Html(tela));
        Assert.Contains("Justificativa: " + Motivo, await gerente.Html("/historico"));

        var alheia = await APagar(await Site.CriarLoja());
        Assert.Equal(HttpStatusCode.NotFound, (await gerente.Get($"/financeiro/contas/{alheia}/cancelar")).StatusCode);
    }

    [Fact]
    public async Task Entrada_pela_tela_pede_o_fornecedor_so_quando_ha_conta()
    {
        var c = await Site.CriarLoja();
        var p = await Produto(c, 20m, 0);
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, c.LojaId);
        var validade = (await Hoje(c)).AddDays(90).ToString("yyyy-MM-dd");
        Task<HttpResponseMessage> Enviar(params (string, string)[] mais) => balcao.Post("/estoque/entrada", null,
            [("ProdutoId", p.ToString()), ("Quantidade", "2"), ("Custo", "10,00"), ("Lote", "L1"), ("Validade", validade), .. mais]);
        await Navegador.RecusadoComMensagem(await Enviar(("Pagar", "true"), ("Vencimento", validade)));
        await Navegador.RecusadoComMensagem(await Enviar(("Pagar", "true"), ("Fornecedor", "Distribuidora")));
        Assert.Equal(0, await Saldo(c, p));
        Assert.Equal(HttpStatusCode.Redirect, (await Enviar(("Pagar", "true"), ("Fornecedor", "Distribuidora"), ("Vencimento", validade))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Enviar(("Pagar", "false"))).StatusCode);
        Assert.Equal(4, await Saldo(c, p));
        Assert.Equal(20m, Assert.Single(await Contas(c, x => x.ListarAsync(TiposDeConta.Pagar))).Conta.Valor);
    }
}

public class InicioTestes(Site site) : ComFinanceiro(site)
{
    [Fact]
    public async Task Pendencias_respeitam_os_prazos()
    {
        var c = await LojaAberta();
        var hoje = await Hoje(c);
        var nomes = new Dictionary<int, string>();
        foreach (var dias in new[] { -1, 0, 15, 16 })
        {
            var p = await Produto(c, 10m, 5);
            await Mudar(c, $"UPDATE lote SET validade = {hoje.AddDays(dias)} WHERE produto_id = {p}");
            nomes[dias] = await Site.NoBanco(c.LojaId, db => db.Produtos.Where(x => x.Id == p).Select(x => x.Nome).SingleAsync());
        }
        await APagar(c, 10m, 3, "Vence em 3");
        await APagar(c, 100m, 4, "Vence em 4");
        await APagar(c, 1_000m, -1, "Venceu ontem");
        var cliente = await Cliente(c, 500m, nome: "Quem deve");
        await CriarDivida(c, cliente, 7m);
        await Mudar(c, $"UPDATE conta SET vencimento = {hoje} WHERE cliente_id = {cliente}");
        await CriarDivida(c, cliente, 70m); // vencida

        var lista = await Pendencias(c);
        var texto = lista.ConvertAll(p => $"{p.Titulo}|{p.Detalhe}");
        Assert.Equal(
        [
            $"Vencido: {nomes[-1]}|5 un. do lote A fora da venda, à espera de baixa", $"Vence hoje: {nomes[0]}|5 un. no lote A",
            $"Vence em 15 dias: {nomes[15]}|5 un. no lote A", $"{Reais(1_000m)} a pagar em atraso|Venceu ontem",
            $"{Reais(10m)} a pagar em até 3 dias|Vence em 3", $"{Reais(70m)} de fiado atrasado|Quem deve",
        ], texto);
        Assert.Equal(3, (await Pendencias(c, comFinanceiro: false)).Count);
    }

    [Fact]
    public async Task Minimo_entrega_e_racao_entram_e_saem_da_lista()
    {
        var c = await LojaAberta();
        var racao = await Produto(c, 10m, 5, Unidades.Quilo);
        await Mudar(c, $"UPDATE produto SET minimo = 4500 WHERE id = {racao}");
        var cliente = await Cliente(c, nome: "Lia");
        var hoje = await Hoje(c);
        await Clientes(c, x => x.SalvarPetAsync(cliente, null, new("Rex", "Cão", racao, 100m, 0.3m, hoje)));
        Assert.Equal(["Ração acabando para 1 pet"], (await Pendencias(c)).Select(p => p.Titulo));
        var venda = await VenderParaOk(c, cliente, racao, Meios.Pix, true, 1_000);
        Assert.Equal(["1 produto abaixo do mínimo", "1 entrega em aberto"], (await Pendencias(c)).Select(p => p.Titulo));
        var entrega = (await EntregaDa(c, venda)).Id;
        await Entregas(c, e => e.SairAsync(entrega));
        Assert.Equal(2, (await Pendencias(c)).Count);
        await Entregas(c, e => e.ConcluirAsync(entrega, null));
        Assert.Equal(["1 produto abaixo do mínimo"], (await Pendencias(c)).Select(p => p.Titulo));
    }

    [Fact]
    public async Task Muitos_lotes_viram_uma_linha_no_fim()
    {
        var c = await Site.CriarLoja();
        for (var i = 0; i < 8; i++) await Produto(c, 10m, 1);
        await Mudar(c, $"UPDATE lote SET validade = {(await Hoje(c)).AddDays(-1)} WHERE loja_id = {c.LojaId}");
        var lista = await Pendencias(c);
        Assert.Equal(6, lista.Count);
        Assert.Equal("Mais 3 lotes vencidos", lista[^1].Titulo);
    }

    /// <summary>Aceite da etapa: nem no HTML escondido, nem no JSON da venda.</summary>
    [Fact]
    public async Task Balcao_nao_recebe_custo_margem_nem_contas_da_loja()
    {
        var c = await LojaAberta(100m);
        var p = await Produto(c, 31.13m, 9, custo: 7.77m); // margem de 23,36
        var cliente = await Cliente(c, 500m);
        await APagar(c, 4_321.09m, 1, "Fornecedor Sigiloso");
        await CriarDivida(c, cliente, 5m);
        var (balcao, _) = await Site.Entrar(Cargos.Balcao, c.LojaId);
        var resposta = await balcao.PostJson("/vender", new { chave = Guid.NewGuid(), pagamento = "dinheiro", itens = new[] { new { produtoId = p, quantidade = 2 } } });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var venda = await Site.NoBanco(c.LojaId, db => db.Vendas.SingleAsync());
        await Baixa(c, p, 1);
        var lote = await Site.NoBanco(c.LojaId, db => db.Lotes.SingleAsync());

        // Unidade, soma vendida, estoque e percentuais, com vírgula ou ponto.
        string[] proibidos = ["7,77", "7.77", "15,54", "15.54", "23,36", "23.36", "46,72", "46.72", "46,62", "46.62", "75,0%", "75.0", "4.321", "4321", "Sigiloso", "argem", "atrasado"];
        List<string> paginas =
        [
            "/", "/vender", $"/vender?cliente={cliente}&repetir=true", $"/vendas/{venda.Id}", "/estoque", "/estoque?todos=true", "/estoque/entrada",
            $"/estoque/baixa/{lote.Id}", "/clientes", $"/clientes/{cliente}", $"/clientes/{cliente}/editar", $"/clientes/{cliente}/pets/novo", "/entregas", "/caixa",
        ];
        var recebido = new List<(string, string)> { ("resposta da venda", await resposta.Content.ReadAsStringAsync()) };
        foreach (var pagina in paginas) recebido.Add((pagina, await balcao.Html(pagina)));
        foreach (var (onde, conteudo) in recebido)
            foreach (var valor in proibidos) Assert.False(conteudo.Contains(valor), $"{onde} mostra {valor}");

        var inicio = recebido.Single(r => r.Item1 == "/").Item2;
        Assert.Contains($"<span class=\"big\">{Reais(62.26m)}</span>vendidos hoje, em 1 venda", inicio);
        Assert.Contains($"Venda {venda.Id}", inicio);
        Assert.DoesNotContain("class=\"bars\"", inicio);

        // A mesma busca acha os valores para quem pode ver.
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, c.LojaId);
        var financeiro = await gerente.Html("/financeiro");
        Assert.All(new[] { "15,54", "46,72", "Sigiloso", "7,77" }, v => Assert.Contains(v, financeiro));
    }
}

public class HistoricoTestes(Site site) : ComFinanceiro(site)
{
    private Task<(List<RegistroNaLista> Registros, long? Proximo)> Ler(Conta c, long? pessoa = null, DateOnly? de = null, DateOnly? ate = null, long? antes = null) =>
        Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDoHistorico>().ListarAsync(new(pessoa, de, ate, antes)));

    [Fact]
    public async Task Conta_quem_fez_o_que_em_frases()
    {
        var c = await LojaAberta(50m);
        var p = await Produto(c, 11.50m, 10, Unidades.Quilo, 6.27m);
        var cliente = await Cliente(c, 100m);
        var venda = await VenderParaOk(c, cliente, p, Pagamentos.Fiado, true, 2_000);
        await Vendas(c, v => v.EstornarAsync(venda, Motivo));
        await Baixa(c, p, 1.5m);
        await Clientes(c, x => x.AlterarAsync(cliente, new("Outro", null, "Rua Nova, 2", 250m, false)));
        await Clientes(c, x => x.SalvarPetAsync(cliente, null, new("Rex", "Cão", p, 1_200m, null, null)));
        await Contas(c, async x => await x.PagarAsync(await APagar(c, 80m)));
        await Site.NaLoja(c.LojaId, s => s.GetRequiredService<ServicoDaLoja>().ConfigurarAsync("Loja", "America/Manaus", 7.5m, 45), c.Id);

        var lista = (await Ler(c)).Registros;
        RegistroNaLista Achar(string acao) => Assert.Single(lista, r => r.Acao == acao);
        Assert.All(lista.Where(r => r.Acao != "Cadastrou pessoa" && r.Acao != "Criou a loja"), r => Assert.Equal("Pessoa da Gerência", r.Pessoa));
        Assert.Equal("Instalação do sistema", Achar("Criou a loja").Pessoa);
        Assert.Matches(@"^Produto: Produto \d+; Lote: A; Quantidade: 10 kg; Validade: \d\d/\d\d/\d{4}; Custo: R\$\s6,27$", Achar("Registrou entrada").Detalhe);
        Assert.Equal($"Total: {Reais(23m)}; Pagamento: Fiado; Itens: 1; Com entrega: sim", Achar("Registrou venda").Detalhe);
        Assert.Equal(new Atalho($"Venda {venda}", $"/vendas/{venda}"), Achar("Estornou venda").Atalho);
        Assert.Equal(Motivo, Achar("Estornou venda").Justificativa);
        Assert.EndsWith($"Quantidade: 1,5 kg; Perda: {Reais(9.41m)}", Achar("Deu baixa").Detalhe);
        Assert.Equal($"Limite de fiado: de {Reais(100m)} para {Reais(250m)}; Mudou o telefone: sim; Mudou o endereço: sim; Ativo: de sim para não", Achar("Alterou cliente").Detalhe);
        Assert.Equal($"Consumo por dia: 1.200 g; Ração: produto {p}", Achar("Cadastrou pet").Detalhe);
        Assert.StartsWith($"/clientes/{cliente}/pets/", Achar("Cadastrou pet").Atalho!.Endereco);
        Assert.Equal($"Para: Fornecedor de Exemplo; Descrição: Boleto; Valor: {Reais(80m)}", Achar("Pagou conta").Detalhe);
        Assert.EndsWith("Fuso: de Brasília para Manaus, Cuiabá e Campo Grande; Desconto máximo: de 5% para 7,5%; Prazo do fiado: de 30 dias para 45 dias",
            Achar("Alterou as configurações da loja").Detalhe);

        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, c.LojaId);
        var tela = await gerente.Html("/historico");
        Assert.Contains("Justificativa: " + Motivo, tela);
        Assert.Contains($"href=\"/vendas/{venda}\"", tela);
    }

    [Fact]
    public async Task Filtra_por_pessoa_e_periodo_e_so_mostra_a_propria_loja()
    {
        var c = await LojaAberta();
        var outra = await Site.CriarPessoa(c.LojaId, Cargos.Balcao);
        await Produto(new Conta(c.LojaId, outra.Id, outra.Usuario), 10m, 1);
        Assert.Equal(["Registrou entrada", "Cadastrou produto"], (await Ler(c, outra.Id)).Registros.Select(r => r.Acao));

        var hoje = await Hoje(c);
        var meiaNoite = new DateTimeOffset(hoje.ToDateTime(new TimeOnly(3, 0)), TimeSpan.Zero);
        await Mudar(c, $"UPDATE auditoria SET criado_em = {meiaNoite.AddSeconds(-1)} WHERE loja_id = {c.LojaId} AND acao = 'Cadastrou produto'");
        await Mudar(c, $"UPDATE auditoria SET criado_em = {meiaNoite} WHERE loja_id = {c.LojaId} AND acao = 'Registrou entrada'");
        var ontem = hoje.AddDays(-1);
        Assert.Equal(["Cadastrou produto"], (await Ler(c, de: ontem, ate: ontem)).Registros.Select(r => r.Acao));
        Assert.Equal(["Registrou entrada"], (await Ler(c, outra.Id, hoje, hoje)).Registros.Select(r => r.Acao));

        var alheia = await Site.CriarLoja();
        Assert.Empty((await Ler(alheia, outra.Id)).Registros);
    }

    [Fact]
    public async Task Pagina_sem_repetir_nem_pular()
    {
        var c = await Site.CriarLoja();
        await Site.NaLoja(c.LojaId, async s =>
        {
            for (var i = 0; i < 118; i++) s.GetRequiredService<Auditor>().Registrar("Teste " + i, "teste", i);
            return await s.GetRequiredService<LojaContexto>().SaveChangesAsync();
        }, c.Id);
        var (vistos, proximo, paginas) = (new List<string>(), (long?)null, 0);
        do
        {
            (var pagina, proximo) = await Ler(c, antes: proximo);
            vistos.AddRange(pagina.Select(r => r.Acao));
            paginas++;
        } while (proximo is not null);
        Assert.Equal((3, 120, 120), (paginas, vistos.Count, vistos.Distinct().Count())); // 118 + loja + pessoa

        var (gerente, _) = await Site.Entrar(Cargos.Gerencia, c.LojaId);
        Assert.Contains("Ver mais antigos", await gerente.Html("/historico"));
        var filtrada = await gerente.Html($"/historico?pessoa={c.Id}&de=2020-01-02&ate=2900-01-02");
        Assert.Contains($"pessoa={c.Id}&de=2020-01-02&ate=2900-01-02&antes=", filtrada);
        Assert.Contains("name=\"de\" type=\"date\" value=\"2020-01-02\"", filtrada);
        Assert.DoesNotContain("__Invariant", filtrada);
    }

    [Theory]
    [InlineData("?de=2026-02-10&ate=2026-02-01")]
    [InlineData("?de=ontem")]
    [InlineData("?de=0001-01-01")]
    [InlineData("?ate=9999-12-31")]
    public async Task Filtro_errado_diz_o_que_corrigir(string filtro)
    {
        var (gerente, _) = await Site.Entrar(Cargos.Gerencia);
        await Navegador.RecusadoComMensagem(await gerente.Get("/historico" + filtro));
    }
}
