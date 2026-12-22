using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using IdentitySignIn = Microsoft.AspNetCore.Identity.SignInResult;

namespace LojaRacao.Web.Pages.Entrar;

[AllowAnonymous]
[EnableRateLimiting("entrar")]
public class SegundaEtapaModel(SignInManager<Usuario> login, UserManager<Usuario> pessoas) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public async Task<IActionResult> OnGetAsync() =>
        await login.GetTwoFactorAuthenticationUserAsync() is null ? RedirectToPage("/Entrar/Index") : Page();

    public Task<IActionResult> OnPostAsync(string? codigo) => ConcluirAsync(
        () => login.TwoFactorAuthenticatorSignInAsync(ServicoDeAcessos.SoCodigo(codigo ?? ""), isPersistent: false, rememberClient: false),
        "O código não confere. Digite o código que aparece agora no aplicativo.");

    public Task<IActionResult> OnPostRecuperacaoAsync(string? codigo) => ConcluirAsync(
        () => login.TwoFactorRecoveryCodeSignInAsync((codigo ?? "").Trim().ToUpperInvariant()),
        "O código de recuperação não confere ou já foi usado.");

    private async Task<IActionResult> ConcluirAsync(Func<Task<IdentitySignIn>> entrar, string recusa)
    {
        if (await login.GetTwoFactorAuthenticationUserAsync() is not { } pessoa) return RedirectToPage("/Entrar/Index");

        var r = await entrar();
        if (r.Succeeded)
            return LocalRedirect(Telas.Destino(await pessoas.GetRolesAsync(pessoa), ReturnUrl, Url.IsLocalUrl(ReturnUrl)));

        ModelState.AddModelError("", r.IsLockedOut
            ? "A conta está bloqueada por excesso de tentativas. Espere 15 minutos e entre de novo."
            : recusa);
        return Page();
    }
}
