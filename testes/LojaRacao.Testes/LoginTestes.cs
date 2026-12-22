using System.Net;
using LojaRacao.Web.Pages.Entrar;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Testes;

public class LoginTestes(Site site) : IClassFixture<Site>
{
    private async Task<Conta> Balcao() => await site.CriarPessoa((await site.CriarLoja()).LojaId, Cargos.Balcao);

    private static async Task RecusadoAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains(IndexModel.Recusa, WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Quinta_senha_errada_bloqueia_por_15_minutos()
    {
        var conta = await Balcao();
        var navegador = site.Abrir();
        for (var i = 0; i < 4; i++) await RecusadoAsync(await navegador.TentarEntrar(conta.Usuario, "senha errada"));
        Assert.Null(await FimDoBloqueio(conta));

        await RecusadoAsync(await navegador.TentarEntrar(conta.Usuario, "senha errada"));
        var falta = (await FimDoBloqueio(conta))!.Value - DateTimeOffset.UtcNow;
        Assert.InRange(falta.TotalMinutes, 14, 15);
        await RecusadoAsync(await navegador.TentarEntrar(conta.Usuario));

        // Vencido o prazo, a senha certa volta a servir.
        await site.NoBanco(conta.LojaId, db => db.Users.Where(u => u.Id == conta.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.UtcNow.AddSeconds(-1))));
        await navegador.Entrar(conta.Usuario);
    }

    [Fact]
    public async Task Senha_certa_zera_a_contagem_de_erros()
    {
        var conta = await Balcao();
        for (var volta = 0; volta < 2; volta++)
        {
            var navegador = site.Abrir();
            for (var i = 0; i < 4; i++) await navegador.TentarEntrar(conta.Usuario, "senha errada");
            await navegador.Entrar(conta.Usuario);
        }
    }

    private Task<DateTimeOffset?> FimDoBloqueio(Conta conta) =>
        site.NoBanco(conta.LojaId, db => db.Users.Where(u => u.Id == conta.Id).Select(u => u.LockoutEnd).SingleAsync());

    [Fact]
    public async Task Usuario_que_nao_existe_recebe_a_mesma_resposta() =>
        await RecusadoAsync(await site.Abrir().TentarEntrar("ninguem"));

    [Theory]
    [InlineData("/entrar", Cargos.Entregador, "/entregas")]
    [InlineData("/entrar?ReturnUrl=%2F", Cargos.Entregador, "/entregas")]
    [InlineData("/entrar", Cargos.Balcao, "/")]
    [InlineData("/entrar?ReturnUrl=%2Fcaixa", Cargos.Balcao, "/caixa")]
    [InlineData("/entrar?ReturnUrl=https%3A%2F%2Fexemplo.com", Cargos.Balcao, "/")]
    [InlineData("/entrar?ReturnUrl=%2F%2Fexemplo.com", Cargos.Balcao, "/")]
    public async Task Depois_do_login_vai_para_uma_tela_do_cargo(string pagina, string cargo, string destino)
    {
        var conta = await site.CriarPessoa((await site.CriarLoja()).LojaId, cargo);
        var r = await site.Abrir().TentarEntrar(conta.Usuario, pagina: pagina);
        Assert.Equal(destino, r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Sair_encerra_a_sessao_e_so_por_POST()
    {
        var (navegador, _) = await site.Entrar(Cargos.Balcao);
        await navegador.Get("/sair");
        Assert.Equal(HttpStatusCode.OK, (await navegador.Get("/")).StatusCode);

        await navegador.Post("/", "/sair");
        Assert.Equal(HttpStatusCode.Redirect, (await navegador.Get("/")).StatusCode);
    }

    [Fact]
    public async Task Troca_da_propria_senha_exige_a_atual()
    {
        var (navegador, conta) = await site.Entrar(Cargos.Balcao);
        const string nova = "outra senha de teste";
        Task<HttpResponseMessage> Trocar(string atual, string senha) =>
            navegador.Post("/conta/senha", null, ("Atual", atual), ("Nova", senha), ("Repetida", senha));

        Assert.Equal(HttpStatusCode.OK, (await Trocar("errada", nova)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Trocar(Site.Senha, "11 letras..")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Trocar(Site.Senha, nova)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await navegador.Get("/")).StatusCode);

        await RecusadoAsync(await site.Abrir().TentarEntrar(conta.Usuario));
        Assert.Equal(HttpStatusCode.Redirect, (await site.Abrir().TentarEntrar(conta.Usuario, nova)).StatusCode);
    }
}
