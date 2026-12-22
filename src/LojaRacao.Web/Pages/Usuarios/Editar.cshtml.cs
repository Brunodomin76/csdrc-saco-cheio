using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace LojaRacao.Web.Pages.Usuarios;

[Authorize(Policy = Politicas.PodeGerenciarUsuarios)]
public class EditarModel(
    ServicoDeAcessos acessos, LojaAtual atual, UserManager<Usuario> pessoas, SignInManager<Usuario> login) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public long Id { get; set; }

    [BindProperty]
    public string? Nome { get; set; }

    [BindProperty]
    public string? Cargo { get; set; }

    [BindProperty]
    public bool Ativo { get; set; }

    public Pessoa Pessoa { get; private set; } = null!;
    public bool SouEu => Id == atual.UsuarioId;
    public SelectList Opcoes { get; } = new(Cargos.Rotulos, "Key", "Value");

    public async Task<IActionResult> OnGetAsync()
    {
        if (await acessos.ObterAsync(Id) is not { } pessoa) return NotFound();
        Pessoa = pessoa;
        (Nome, Cargo, Ativo) = (pessoa.Nome, pessoa.Cargo, pessoa.Ativo);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var r = await acessos.AlterarAsync(Id, Nome ?? "", Cargo ?? "", Ativo);
        // O nome no menu vem do cookie.
        if (r is { Ok: true } && SouEu && await pessoas.GetUserAsync(User) is { } eu) await login.RefreshSignInAsync(eu);
        return await ResponderAsync(r, "Cadastro salvo.");
    }

    public async Task<IActionResult> OnPostSenhaAsync(string? senha) =>
        await ResponderAsync(await acessos.RedefinirSenhaAsync(Id, senha ?? ""), "Senha definida. Entregue pessoalmente.");

    public async Task<IActionResult> OnPostDuasEtapasAsync() =>
        await ResponderAsync(await acessos.RedefinirDuasEtapasAsync(Id), "Segunda etapa desligada.");

    private async Task<IActionResult> ResponderAsync(Resultado? r, string aviso)
    {
        if (r is null) return NotFound();
        if (r.Ok)
        {
            TempData["Aviso"] = aviso;
            return RedirectToPage(new { Id });
        }
        ModelState.Clear();
        ModelState.AddModelError("", r.Erro!);
        if (await acessos.ObterAsync(Id) is not { } pessoa) return NotFound();
        Pessoa = pessoa;
        Nome ??= pessoa.Nome;
        Cargo ??= pessoa.Cargo;
        return Page();
    }
}
