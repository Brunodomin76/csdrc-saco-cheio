using LojaRacao.Web.Modulos.Entregas;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Entregas;

[Authorize(Policy = Politicas.PodeCuidarDeEntregas)]
public class IndexModel(ServicoDeEntregas entregas) : PageModel
{
    public List<EntregaNaLista> Entregas { get; private set; } = [];

    public async Task OnGetAsync() => Entregas = await entregas.ListarAsync();

    public async Task<IActionResult> OnPostSairAsync(long id) =>
        await ResponderAsync(await entregas.SairAsync(id), "A entrega está em rota.");

    public async Task<IActionResult> OnPostConcluirAsync(long id, string? meio) =>
        await ResponderAsync(await entregas.ConcluirAsync(id, meio), "Entrega concluída.");

    private async Task<IActionResult> ResponderAsync(Resultado? r, string aviso)
    {
        if (r is null) return NotFound();
        if (r.Ok)
        {
            TempData["Aviso"] = aviso;
            return RedirectToPage(new { handler = "" });
        }
        ModelState.AddModelError("", r.Erro!);
        await OnGetAsync();
        return Page();
    }
}
