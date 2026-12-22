using System.Net;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;

namespace LojaRacao.Testes;

public class SiteEmProducao(string? pasta, string? conexao = null) : Site
{
    protected override void ConfigureWebHost(IWebHostBuilder host)
    {
        base.ConfigureWebHost(host);
        host.UseEnvironment("Production");
        if (pasta is not null) host.UseSetting("Chaves:Pasta", pasta);
        if (conexao is not null)
            host.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection([new("ConnectionStrings:Loja", conexao)]));
    }
}

public class ProducaoTestes(Site site) : IClassFixture<Site>
{
    [Fact]
    public async Task Saude_abre_sem_login_e_so_diz_sim_ou_nao()
    {
        var r = await site.Abrir().Get("/saude");
        Assert.Equal((HttpStatusCode.OK, "Healthy"), (r.StatusCode, await r.Content.ReadAsStringAsync()));

        await using var semBanco = new SiteEmProducao(Path.GetTempPath(), "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x");
        r = await semBanco.Abrir().Get("/saude");
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "Unhealthy"), (r.StatusCode, await r.Content.ReadAsStringAsync()));
    }

    /// <summary>Aceite da etapa: cada site aqui é uma cópia do servidor que acabou de ligar.</summary>
    [Fact]
    public async Task Reiniciar_nao_derruba_o_login()
    {
        var (pasta, outra) = (Directory.CreateTempSubdirectory("chaves-"), Directory.CreateTempSubdirectory("chaves-"));
        try
        {
            string cookie;
            await using (var antes = new SiteEmProducao(pasta.FullName))
            {
                var conta = await antes.CriarPessoa((await antes.CriarLoja()).LojaId, Cargos.Balcao);
                var r = await antes.Abrir().TentarEntrar(conta.Usuario);
                cookie = r.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("loja=")).Split(';')[0];
            }
            Assert.Equal(HttpStatusCode.OK, await Abrir(pasta));
            Assert.Equal(HttpStatusCode.Redirect, await Abrir(outra)); // com outras chaves, o login cai

            async Task<HttpStatusCode> Abrir(DirectoryInfo chaves)
            {
                await using var depois = new SiteEmProducao(chaves.FullName);
                using var cliente = depois.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = false, BaseAddress = new Uri("https://localhost") });
                cliente.DefaultRequestHeaders.Add("Cookie", cookie);
                return (await cliente.GetAsync("/vender")).StatusCode;
            }
        }
        finally
        {
            pasta.Delete(true);
            outra.Delete(true);
        }
    }

    [Fact]
    public void Producao_sem_a_pasta_das_chaves_nao_liga()
    {
        using var semPasta = new SiteEmProducao(null);
        Assert.Contains("Chaves:Pasta", Assert.Throws<InvalidOperationException>(() => semPasta.CreateClient()).Message);
    }

    [Fact]
    public async Task O_script_de_producao_tem_todas_as_migracoes()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(pasta.FullName, "LojaRacao.slnx"))) pasta = pasta.Parent!;
        var script = await File.ReadAllTextAsync(Path.Combine(pasta.FullName, "producao", "banco", "migracoes.sql"));
        var atual = await site.NoBanco(0, db => Task.FromResult(
            db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent)));
        static string Igualar(string texto) => texto.ReplaceLineEndings("\n").Trim();
        Assert.True(Igualar(atual) == Igualar(script), "Gere de novo o producao/banco/migracoes.sql. O comando está no producao/README.md.");
    }
}
