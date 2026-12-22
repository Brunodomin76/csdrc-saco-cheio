using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Estoque;

[Authorize(Policy = Politicas.PodeMovimentarEstoque)]
public class AbrirModel(ServicoDeEstoque estoque) : PageModel
{
    public Abertura? Abertura { get; private set; }

    public Task<IActionResult> OnGetAsync(long id) => MostrarAsync(id);

    public async Task<IActionResult> OnPostAsync(long id)
    {
        var r = await estoque.AbrirSacoAsync(id);
        if (r is null) return NotFound();
        if (!r.Ok) return await MostrarAsync(id, r.Erro);
        TempData["Aviso"] = "Saco aberto. O peso já está no granel.";
        return RedirectToPage("/Estoque/Index");
    }

    private async Task<IActionResult> MostrarAsync(long id, string? erroDoEnvio = null)
    {
        if (await estoque.PreverAberturaAsync(id) is not { } previsao) return NotFound();
        Abertura = previsao.Abertura;
        if ((erroDoEnvio ?? previsao.Erro) is { } erro) ModelState.AddModelError("", erro);
        return Page();
    }
}
