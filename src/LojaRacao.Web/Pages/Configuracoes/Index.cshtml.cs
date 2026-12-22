using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace LojaRacao.Web.Pages.Configuracoes;

[Authorize(Policy = Politicas.PodeConfigurarLoja)]
public class IndexModel(ServicoDaLoja lojas) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Informe o nome da loja.")]
    public string Nome { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Escolha o fuso horário.")]
    public string Fuso { get; set; } = "";

    [BindProperty, Display(Name = "Desconto"), Required(ErrorMessage = "Informe o desconto máximo.")]
    public decimal? DescontoMaxPct { get; set; }

    [BindProperty, Display(Name = "Prazo do fiado"), Required(ErrorMessage = "Informe o prazo do fiado.")]
    public int? PrazoFiadoDias { get; set; }

    public SelectList Opcoes { get; } = new(ServicoDaLoja.Fusos, "Key", "Value");

    public async Task OnGetAsync()
    {
        var loja = await lojas.ObterAsync();
        (Nome, Fuso, DescontoMaxPct, PrazoFiadoDias) = (loja.Nome, loja.Fuso, loja.DescontoMaxPct, loja.PrazoFiadoDias);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var r = await lojas.ConfigurarAsync(Nome, Fuso, DescontoMaxPct!.Value, PrazoFiadoDias!.Value);
        if (!r.Ok)
        {
            ModelState.AddModelError("", r.Erro!);
            return Page();
        }
        TempData["Aviso"] = "Configurações salvas.";
        return RedirectToPage();
    }
}
