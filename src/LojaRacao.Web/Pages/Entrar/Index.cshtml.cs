using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace LojaRacao.Web.Pages.Entrar;

[AllowAnonymous]
[EnableRateLimiting("entrar")]
public class IndexModel(SignInManager<Usuario> login, UserManager<Usuario> pessoas, IPasswordHasher<Usuario> hash) : PageModel
{
    // A mesma resposta para usuário inexistente, senha errada, bloqueio e conta desativada, para não revelar quem existe.
    public const string Recusa =
        "Usuário ou senha incorretos. Depois de 5 erros seguidos, a conta fica bloqueada por 15 minutos.";

    [BindProperty, Required(ErrorMessage = "Informe o usuário.")]
    public string Usuario { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe a senha.")]
    public string Senha { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet() => User.Identity!.IsAuthenticated ? IrParaPrimeiraTela() : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (User.Identity!.IsAuthenticated) return IrParaPrimeiraTela();
        if (!ModelState.IsValid) return Page();

        var pessoa = await pessoas.FindByNameAsync(Usuario.Trim());
        if (pessoa is null)
        {
            // Gasta o mesmo tempo de uma conferência real.
            hash.HashPassword(new Usuario { Nome = "" }, Senha);
            return Recusar();
        }

        var r = await login.PasswordSignInAsync(pessoa, Senha, isPersistent: false, lockoutOnFailure: true);
        if (r.RequiresTwoFactor) return RedirectToPage("/Entrar/SegundaEtapa", new { ReturnUrl });
        if (!r.Succeeded) return Recusar();
        return LocalRedirect(Telas.Destino(await pessoas.GetRolesAsync(pessoa), ReturnUrl, Url.IsLocalUrl(ReturnUrl)));
    }

    private PageResult Recusar()
    {
        ModelState.AddModelError("", Recusa);
        return Page();
    }

    private LocalRedirectResult IrParaPrimeiraTela() => LocalRedirect(Telas.Do(User).FirstOrDefault()?.Endereco ?? "/");
}
