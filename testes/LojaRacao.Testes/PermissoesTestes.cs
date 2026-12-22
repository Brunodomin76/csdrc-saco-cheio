using System.Net;
using System.Text.RegularExpressions;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Testes;

public partial class PermissoesTestes(Site site) : IClassFixture<Site>
{
    // Copiado da seção 6 da especificação, e não do código, para acusar mudança por engano.
    private static readonly Dictionary<string, string[]> Permitidas = new()
    {
        [Cargos.Gerencia] = ["/", "/vender", "/estoque", "/clientes", "/entregas", "/caixa", "/financeiro", "/historico", "/usuarios", "/configuracoes"],
        [Cargos.Balcao] = ["/", "/vender", "/estoque", "/clientes", "/entregas", "/caixa"],
        [Cargos.Entregador] = ["/entregas"],
    };

    public static TheoryData<string> TodosOsCargos => [.. Permitidas.Keys];

    [Theory, MemberData(nameof(TodosOsCargos))]
    public async Task Cada_cargo_ve_so_o_proprio_menu_e_o_resto_devolve_403(string cargo)
    {
        var (navegador, _) = await site.Entrar(cargo);
        var menu = Regex.Match(await navegador.Html("/entregas"), "<nav.*?</nav>", RegexOptions.Singleline).Value;
        Assert.Equal(Permitidas[cargo], EnderecoDoMenu().Matches(menu).Select(m => m.Groups[1].Value));

        foreach (var endereco in Permitidas[Cargos.Gerencia].Append("/usuarios/novo").Append("/usuarios/1").Append("/estoque/produtos/novo").Append("/financeiro/nova-conta").Append("/financeiro/contas/1/cancelar"))
        {
            var r = await navegador.Get(endereco);
            var esperado = Permitidas[cargo].Contains(endereco) || (cargo == Cargos.Gerencia && (endereco.EndsWith("/novo") || endereco.EndsWith("/nova-conta")))
                ? HttpStatusCode.OK
                : cargo == Cargos.Gerencia ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden;
            Assert.True(esperado == r.StatusCode, $"{cargo} em {endereco}: esperado {esperado}, veio {r.StatusCode}");
        }
    }

    [Theory]
    [InlineData("/configuracoes")]
    [InlineData("/usuarios/novo")]
    [InlineData("/usuarios/1")]
    [InlineData("/usuarios/1?handler=Senha")]
    [InlineData("/usuarios/1?handler=DuasEtapas")]
    [InlineData("/estoque/produtos/novo")]
    [InlineData("/estoque/produtos/1")]
    [InlineData("/vendas/1")]
    [InlineData("/financeiro/nova-conta")]
    [InlineData("/financeiro/contas/1/cancelar")]
    [InlineData("/financeiro?handler=Pagar")]
    [InlineData("/financeiro?handler=Receber")]
    public async Task Envio_de_formulario_tambem_confere_o_cargo(string destino)
    {
        var (navegador, _) = await site.Entrar(Cargos.Balcao);
        Assert.Equal(HttpStatusCode.Forbidden, (await navegador.Post("/", destino, ("Nome", "x"))).StatusCode);
    }

    [Fact]
    public async Task Sem_login_toda_pagina_leva_para_entrar()
    {
        foreach (var endereco in Permitidas[Cargos.Gerencia].Append("/conta/senha").Append("/conta/duas-etapas").Append("/nao-existe"))
        {
            var r = await site.Abrir().Get(endereco);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.StartsWith("https://localhost/entrar", r.Headers.Location!.ToString());
        }
    }

    [Fact]
    public void Toda_pagina_declara_quem_pode_abrir()
    {
        string[] publicas = ["Entrar.IndexModel", "Entrar.SegundaEtapaModel", "Erro.IndexModel"];
        string[] deQualquerCargo = ["Conta.SenhaModel", "Conta.DuasEtapasModel", "Sair.IndexModel"];
        var paginas = typeof(Program).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(PageModel))).ToList();
        Assert.NotEmpty(paginas);

        foreach (var pagina in paginas)
        {
            var nome = pagina.FullName!.Replace("LojaRacao.Web.Pages.", "");
            var regra = pagina.GetCustomAttributes(true).OfType<IAuthorizeData>().SingleOrDefault();
            var publica = pagina.GetCustomAttributes(true).OfType<IAllowAnonymous>().Any();
            Assert.True(publica == publicas.Contains(nome), $"{nome}: acesso público inesperado");
            if (publica) continue;
            Assert.True(regra is not null, $"{nome}: falta [Authorize]");
            Assert.True(regra.Policy is null == deQualquerCargo.Contains(nome), $"{nome}: política inesperada");
        }
    }

    [GeneratedRegex("href=\"([^\"]+)\"")]
    private static partial Regex EnderecoDoMenu();
}
