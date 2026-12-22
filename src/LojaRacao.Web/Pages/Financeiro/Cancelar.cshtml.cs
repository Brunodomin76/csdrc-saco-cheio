using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Financeiro;

[Authorize(Policy = Politicas.PodeVerFinanceiro)]
public class CancelarModel(ServicoDeContas contas) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public long Id { get; set; }

    [BindProperty, Required(ErrorMessage = "Escreva a justificativa.")]
    public string Justificativa { get; set; } = "";

    public ContaFinanceira Conta { get; private set; } = null!;

    public Task<IActionResult> OnGetAsync() => MostrarAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        if (ModelState.IsValid)
        {
            var r = await contas.CancelarAsync(Id, Justificativa);
            if (r is null) return NotFound();
            if (r.Ok)
            {
                TempData["Aviso"] = "Conta cancelada.";
                return RedirectToPage("/Financeiro/Index");
            }
            ModelState.AddModelError("", r.Erro!);
        }
        return await MostrarAsync();
    }

    private async Task<IActionResult> MostrarAsync()
    {
        if (await contas.ObterAPagarAsync(Id) is not { } conta) return NotFound();
        Conta = conta;
        return Page();
    }
}
