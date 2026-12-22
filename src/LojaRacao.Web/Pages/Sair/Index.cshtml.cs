using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Sair;

[Authorize]
[PermitidoSemDuasEtapas]
public class IndexModel(SignInManager<Usuario> login) : PageModel
{
    // Sair muda o estado da sessão, então só acontece por POST.
    public IActionResult OnGet() => Redirect("/entrar");

    public async Task<IActionResult> OnPostAsync()
    {
        await login.SignOutAsync();
        return Redirect("/entrar");
    }
}
