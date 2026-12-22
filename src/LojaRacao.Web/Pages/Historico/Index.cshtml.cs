using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Historico;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Historico;

[Authorize(Policy = Politicas.PodeVerHistorico)]
public class IndexModel(ServicoDoHistorico historico, ServicoDaLoja loja) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public long? Pessoa { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? De { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? Ate { get; set; }

    /// <summary>De onde a página continua.</summary>
    [BindProperty(SupportsGet = true)]
    public long? Antes { get; set; }

    public List<KeyValuePair<long, string>> Pessoas { get; private set; } = [];
    public List<RegistroNaLista> Registros { get; private set; } = [];
    public long? Proximo { get; private set; }
    public TimeZoneInfo Fuso { get; private set; } = TimeZoneInfo.Utc;
    public bool Filtrado => Pessoa is not null || De is not null || Ate is not null;

    public async Task OnGetAsync()
    {
        Pessoas = [.. (await historico.PessoasAsync()).OrderBy(p => p.Value, StringComparer.CurrentCulture)];
        Fuso = await loja.FusoAsync();
        if (ModelState.IsValid && (Fora(De) || Fora(Ate))) ModelState.AddModelError("", "Confira o ano das datas.");
        if (ModelState.IsValid && De > Ate) ModelState.AddModelError("", "A data inicial precisa vir antes da final.");
        if (ModelState.IsValid) (Registros, Proximo) = await historico.ListarAsync(new(Pessoa, De, Ate, Antes));
    }

    private static bool Fora(DateOnly? dia) => dia < ServicoDoHistorico.PrimeiroDia || dia > ServicoDoHistorico.UltimoDia;
}
