using System.Net;
using LojaRacao.Web.Comandos;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Infra;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace LojaRacao.Testes;

public class ConfiguracoesTestes(Site site) : IClassFixture<Site>
{
    private static (string, string)[] Campos(string desconto, string prazo, string fuso = "America/Manaus") =>
        [("Nome", "Loja Nova"), ("Fuso", fuso), ("DescontoMaxPct", desconto), ("PrazoFiadoDias", prazo)];

    private Task<Loja> Loja(long id) => site.NoBanco(id, db => db.Lojas.AsNoTracking().SingleAsync());

    [Fact]
    public async Task Gerencia_muda_as_regras_da_loja_com_auditoria()
    {
        var (gerente, conta) = await site.Entrar(Cargos.Gerencia);
        Assert.Equal(HttpStatusCode.Redirect, (await gerente.Post("/configuracoes", null, Campos("7,5", "45"))).StatusCode);

        var loja = await Loja(conta.LojaId);
        Assert.Equal(("Loja Nova", "America/Manaus", 7.5m, 45), (loja.Nome, loja.Fuso, loja.DescontoMaxPct, loja.PrazoFiadoDias));
        Assert.Contains("value=\"7,50\"", await gerente.Html("/configuracoes"));

        var registro = await site.NoBanco(conta.LojaId, db => db.Auditoria.OrderByDescending(a => a.Id).FirstAsync());
        Assert.Equal((conta.Id, "loja"), (registro.UsuarioId!.Value, registro.Entidade));
        Assert.Contains("5", registro.Antes);
        Assert.Contains("7.5", registro.Depois);
    }

    [Theory]
    [InlineData("5.5", "30", "America/Manaus")]
    [InlineData("100,01", "30", "America/Manaus")]
    [InlineData("-1", "30", "America/Manaus")]
    [InlineData("5,555", "30", "America/Manaus")]
    [InlineData("", "30", "America/Manaus")]
    [InlineData("5", "0", "America/Manaus")]
    [InlineData("5", "abc", "America/Manaus")]
    [InlineData("5", "30", "Marte")]
    public async Task Valor_invalido_e_recusado_no_servidor(string desconto, string prazo, string fuso)
    {
        var (gerente, conta) = await site.Entrar(Cargos.Gerencia);
        Assert.Equal(HttpStatusCode.OK, (await gerente.Post("/configuracoes", null, Campos(desconto, prazo, fuso))).StatusCode);
        Assert.NotEqual("Loja Nova", (await Loja(conta.LojaId)).Nome);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Desconto_zero_na_criacao_nao_vira_o_padrao_do_banco(int desconto)
    {
        var id = await site.NaLoja(null, async s =>
        {
            var db = s.GetRequiredService<LojaContexto>();
            var loja = new Loja { Nome = "x", DescontoMaxPct = desconto };
            db.Lojas.Add(loja);
            await db.SaveChangesAsync();
            return loja.Id;
        });
        Assert.Equal(desconto, (await Loja(id)).DescontoMaxPct);
    }

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1234,5", 1234.5)]
    [InlineData("1.000", 1000)]
    [InlineData("0", 0)]
    public void Le_numero_brasileiro(string texto, double esperado)
    {
        Assert.True(LeitorDecimal.Ler(texto, out var valor));
        Assert.Equal((decimal)esperado, valor);
    }

    [Theory]
    [InlineData("5.5")]
    [InlineData("12.34,5")]
    [InlineData("1,2,3")]
    [InlineData("R$ 5")]
    [InlineData("")]
    [InlineData("99999999999999999999999999999999")]
    public void Recusa_numero_ambiguo(string texto) => Assert.False(LeitorDecimal.Ler(texto, out _));

    [Fact]
    public async Task Dados_ficticios_so_em_Development_e_uma_vez()
    {
        Task<Resultado> Carregar(string ambiente) => site.NaLoja(null,
            s => Executor.CarregarFicticiosAsync(s, new HostingEnvironment { EnvironmentName = ambiente }, Site.Senha));

        Assert.False((await Carregar(Environments.Production)).Ok);
        Assert.False((await Carregar(Environments.Staging)).Ok);
        Assert.Null((await Carregar(Environments.Development)).Erro);
        Assert.False((await Carregar(Environments.Development)).Ok);

        await site.Abrir().Entrar(Executor.UsuarioFicticio);
        await site.Abrir().Entrar("entregador.exemplo");
    }
}
