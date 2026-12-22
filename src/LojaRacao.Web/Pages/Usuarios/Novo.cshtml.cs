using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace LojaRacao.Web.Pages.Usuarios;

[Authorize(Policy = Politicas.PodeGerenciarUsuarios)]
public class NovoModel(ServicoDeAcessos acessos) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Informe o nome.")]
    public string Nome { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe o usuário.")]
    public string Usuario { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Escolha o cargo.")]
    public string Cargo { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe a senha inicial.")]
    public string Senha { get; set; } = "";

    public SelectList Opcoes { get; } = new(Cargos.Rotulos, "Key", "Value");

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var r = await acessos.CriarAsync(Nome, Usuario, Cargo, Senha);
        if (!r.Ok)
        {
            ModelState.AddModelError("", r.Erro!);
            return Page();
        }
        TempData["Aviso"] = $"{Nome.Trim()} já pode entrar com o usuário {Usuario.Trim()}.";
        return RedirectToPage("/Usuarios/Index");
    }
}
