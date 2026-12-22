using System.Net;
using LojaRacao.Web.Seguranca;

namespace LojaRacao.Testes;

public class ProtecoesTestes(Site site) : IClassFixture<Site>
{
    [Fact]
    public async Task Paginas_saem_com_os_cabecalhos_de_seguranca()
    {
        var (navegador, _) = await site.Entrar(Cargos.Entregador);
        foreach (var endereco in new[] { "/entregas", "/financeiro", "/nao-existe" })
        {
            var r = await navegador.Get(endereco);
            var politica = r.Headers.GetValues("Content-Security-Policy").Single();
            Assert.Contains("default-src 'self'", politica);
            Assert.DoesNotContain("unsafe", politica);
            Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        }
    }

    [Fact]
    public async Task Paginas_nao_tem_estilo_nem_script_embutido_que_a_CSP_bloquearia()
    {
        var (navegador, conta) = await site.Entrar(Cargos.Gerencia);
        var paginas = new List<string> { await site.Abrir().Html("/entrar") };
        foreach (var endereco in new[] { "/", "/conta/senha", "/conta/duas-etapas", "/usuarios", "/usuarios/novo", $"/usuarios/{conta.Id}", "/configuracoes" })
            paginas.Add(await navegador.Html(endereco));
        Assert.All(paginas, html => Assert.DoesNotMatch("(?i)<style|\\sstyle=|\\son[a-z]+=|<script(?![^>]*\\ssrc=)", html));
    }

    [Fact]
    public async Task Nenhum_cookie_sai_sem_as_protecoes()
    {
        var conta = await site.CriarPessoa((await site.CriarLoja()).LojaId, Cargos.Balcao);
        var navegador = site.Abrir();
        var cookies = (await navegador.Get("/entrar")).Headers.GetValues("Set-Cookie")
            .Concat((await navegador.TentarEntrar(conta.Usuario)).Headers.GetValues("Set-Cookie")).ToList();
        Assert.Contains(cookies, c => c.StartsWith("loja="));
        foreach (var cookie in cookies)
        {
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Matches("(?i)samesite=(lax|strict)", cookie);
        }
    }

    [Theory]
    [InlineData("/entrar")]
    [InlineData("/sair")]
    [InlineData("/conta/senha")]
    public async Task Envio_sem_token_e_recusado(string endereco)
    {
        var navegador = endereco == "/entrar" ? site.Abrir() : (await site.Entrar(Cargos.Balcao)).Navegador;
        var r = await navegador.Cliente.PostAsync(endereco, new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("Volte, atualize", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HTTPS_manda_HSTS()
    {
        using var cliente = site.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://loja.exemplo") });
        Assert.True((await cliente.GetAsync("/entrar")).Headers.Contains("Strict-Transport-Security"));
    }

    [Theory]
    [InlineData("/css/site.css")]
    [InlineData("/fontes/barlow-latin-400-normal.woff2")]
    public async Task Estilo_e_fontes_abrem_sem_login(string arquivo) =>
        Assert.Equal(HttpStatusCode.OK, (await site.Abrir().Get(arquivo)).StatusCode);
}

public class SiteComLimite : Site
{
    protected override int TentativasPorMinuto => 3;
}

public class LimiteTestes(SiteComLimite site) : IClassFixture<SiteComLimite>
{
    [Fact]
    public async Task Entrar_tem_limite_de_tentativas_por_endereco()
    {
        var navegador = site.Abrir();
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await navegador.TentarEntrar("ninguem")).StatusCode);

        var r = await navegador.TentarEntrar("ninguem");
        Assert.Equal(HttpStatusCode.TooManyRequests, r.StatusCode);
        Assert.Contains("Muitas tentativas", await r.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await navegador.Get("/entrar")).StatusCode);
    }
}
