using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Modulos.Inicio;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages;

[Authorize(Policy = Politicas.PodeVerInicio)]
public class IndexModel(
    ServicoDoInicio inicio, ServicoDeResultado resultado, ServicoDeVendas vendas, ServicoDeCaixa caixa, ServicoDaLoja loja,
    IAuthorizationService permissoes) : PageModel
{
    private const int QuantasVendas = 6;

    public VendasDoDia Hoje { get; private set; } = null!;
    /// <summary>Nulo com o caixa fechado.</summary>
    public decimal? NoCaixa { get; private set; }
    public List<Pendencia> Pendencias { get; private set; } = [];
    /// <summary>Só para quem vê o Financeiro. Os demais recebem as últimas vendas.</summary>
    public List<VendasDoDia>? Dias { get; private set; }
    public List<VendaNaLista> Ultimas { get; private set; } = [];
    public TimeZoneInfo Fuso { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync()
    {
        var comFinanceiro = (await permissoes.AuthorizeAsync(User, Politicas.PodeVerFinanceiro)).Succeeded;
        if (comFinanceiro) Dias = await resultado.VendasPorDiaAsync();
        else
        {
            Ultimas = await vendas.UltimasAsync(QuantasVendas);
            Fuso = await loja.FusoAsync();
        }
        Hoje = Dias?[^1] ?? (await resultado.VendasPorDiaAsync(1))[0];
        NoCaixa = await caixa.ObterAsync() is { Aberto: true } aberto ? aberto.Esperado : null;
        Pendencias = await inicio.PendenciasAsync(comFinanceiro);
    }
}
