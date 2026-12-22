using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Conta;

[Authorize]
public class SenhaModel(ServicoDeAcessos acessos, UserManager<Usuario> pessoas, SignInManager<Usuario> login) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Informe a senha atual.")]
    public string Atual { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe a senha nova.")]
    public string Nova { get; set; } = "";

    [BindProperty, Compare(nameof(Nova), ErrorMessage = "As senhas novas não são iguais.")]
    public string? Repetida { get; set; }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        if (await pessoas.GetUserAsync(User) is not { } eu) return Challenge();

        var r = await acessos.TrocarMinhaSenhaAsync(eu, Atual, Nova);
        if (!r.Ok)
        {
            ModelState.AddModelError("", r.Erro!);
            return Page();
        }
        await login.RefreshSignInAsync(eu);
        TempData["Aviso"] = "Senha trocada. Os outros aparelhos vão pedir login de novo.";
        return RedirectToPage();
    }
}
