using System.Net;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Testes;

public class DuasEtapasTestes(Site site) : IClassFixture<Site>
{
    private const string Tela = "/conta/duas-etapas";
    private const string Codigo = "/entrar/segunda-etapa";

    [Fact]
    public async Task T17_Gerencia_sem_segunda_etapa_vai_para_a_configuracao()
    {
        var conta = await site.CriarLoja();
        var navegador = site.Abrir();
        await navegador.Entrar(conta.Usuario);

        foreach (var endereco in new[] { "/financeiro", "/", "/usuarios", "/conta/senha" })
        {
            var r = await navegador.Get(endereco);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal(Tela, r.Headers.Location!.ToString());
        }

        // Enviar direto o formulário também não funciona.
        var envio = await navegador.Post(Tela, "/configuracoes",
            ("Nome", "Invadida"), ("Fuso", "America/Manaus"), ("DescontoMaxPct", "90"), ("PrazoFiadoDias", "30"));
        Assert.Equal(Tela, envio.Headers.Location!.ToString());
        Assert.NotEqual("Invadida", await site.NoBanco(conta.LojaId, db => db.Lojas.Select(l => l.Nome).SingleAsync()));

        await navegador.LigarDuasEtapas();
        Assert.Equal(HttpStatusCode.OK, (await navegador.Get("/financeiro")).StatusCode);
    }

    [Fact]
    public async Task Balcao_nao_e_obrigado() =>
        Assert.Equal(HttpStatusCode.OK, (await (await site.Entrar(Cargos.Balcao)).Navegador.Get("/")).StatusCode);

    [Fact]
    public async Task Codigo_errado_nao_liga()
    {
        var conta = await site.CriarLoja();
        var navegador = site.Abrir();
        await navegador.Entrar(conta.Usuario);
        var r = await navegador.Post(Tela, Tela + "?handler=Ligar", ("codigo", "abc"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await navegador.Get("/financeiro")).StatusCode);
    }

    [Fact]
    public async Task Login_pede_o_codigo_e_so_entra_com_ele()
    {
        var conta = await site.CriarLoja();
        var primeiro = site.Abrir();
        await primeiro.Entrar(conta.Usuario);
        var (chave, _) = await primeiro.LigarDuasEtapas();

        var navegador = site.Abrir();
        var r = await navegador.TentarEntrar(conta.Usuario, pagina: "/entrar?ReturnUrl=%2Ffinanceiro");
        var etapa = r.Headers.Location!.ToString();
        Assert.StartsWith(Codigo, etapa);
        Assert.Equal(HttpStatusCode.Redirect, (await navegador.Get("/financeiro")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await navegador.Post(etapa, null, ("codigo", "abc"))).StatusCode);
        var entrou = await navegador.Post(etapa, null, ("codigo", Navegador.CodigoAtual(chave)));
        Assert.Equal("/financeiro", entrou.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await navegador.Get("/financeiro")).StatusCode);
    }

    [Fact]
    public async Task Cinco_codigos_errados_bloqueiam_a_conta()
    {
        var conta = await site.CriarLoja();
        var primeiro = site.Abrir();
        await primeiro.Entrar(conta.Usuario);
        var (chave, _) = await primeiro.LigarDuasEtapas();

        var navegador = site.Abrir();
        await navegador.Entrar(conta.Usuario);
        for (var i = 0; i < 5; i++) await navegador.Post(Codigo, null, ("codigo", "abc"));
        var r = await navegador.Post(Codigo, null, ("codigo", Navegador.CodigoAtual(chave)));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("bloqueada", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Codigo_de_recuperacao_serve_uma_vez()
    {
        var conta = await site.CriarLoja();
        var primeiro = site.Abrir();
        await primeiro.Entrar(conta.Usuario);
        var (_, codigos) = await primeiro.LigarDuasEtapas();
        Assert.Equal(10, codigos.Distinct().Count());
        Assert.DoesNotContain(codigos[0], await primeiro.Html(Tela));

        async Task<HttpStatusCode> Usar(string codigo)
        {
            var navegador = site.Abrir();
            await navegador.Entrar(conta.Usuario);
            return (await navegador.Post(Codigo, Codigo + "?handler=Recuperacao", ("codigo", codigo))).StatusCode;
        }
        Assert.Equal(HttpStatusCode.Redirect, await Usar(codigos[0].ToLowerInvariant()));
        Assert.Equal(HttpStatusCode.OK, await Usar(codigos[0]));
    }

    [Fact]
    public async Task Gerar_codigos_e_trocar_aplicativo_exigem_a_senha()
    {
        var (navegador, conta) = await site.Entrar(Cargos.Gerencia);
        Task<HttpResponseMessage> Enviar(string acao, string senha) => navegador.Post(Tela, $"{Tela}?handler={acao}", ("senha", senha));

        Assert.Equal(HttpStatusCode.OK, (await Enviar("Codigos", "errada")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Enviar("Trocar", "errada")).StatusCode);
        Assert.True(await Ligada(conta));

        Assert.Equal(HttpStatusCode.Redirect, (await Enviar("Codigos", Site.Senha)).StatusCode);
        Assert.Contains("Guarde os códigos", await navegador.Html(Tela));

        Assert.Equal(HttpStatusCode.Redirect, (await Enviar("Trocar", Site.Senha)).StatusCode);
        Assert.False(await Ligada(conta));
        Assert.Equal(Tela, (await navegador.Get("/")).Headers.Location!.ToString());
    }

    private Task<bool> Ligada(Conta conta) =>
        site.NoBanco(conta.LojaId, db => db.Users.Where(u => u.Id == conta.Id).Select(u => u.TwoFactorEnabled).SingleAsync());
}
