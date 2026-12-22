using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Clientes;

/// <summary>Campos iguais no cadastro e na edição. Cada página declara a própria permissão.</summary>
public abstract class FormularioDeCliente(ServicoDeClientes clientes, IAuthorizationService permissoes) : PageModel
{
    protected ServicoDeClientes Clientes { get; } = clientes;

    [BindProperty, Required(ErrorMessage = "Informe o nome.")]
    public string Nome { get; set; } = "";

    [BindProperty]
    public string? Telefone { get; set; }

    [BindProperty]
    public string? Endereco { get; set; }

    [BindProperty, Display(Name = "Limite de fiado")]
    public decimal? Limite { get; set; }

    [BindProperty]
    public bool Ativo { get; set; } = true;

    public bool Editando { get; protected set; }
    public bool PodeMudarLimite { get; private set; }

    protected async Task<IActionResult> MostrarAsync()
    {
        PodeMudarLimite = (await permissoes.AuthorizeAsync(User, Politicas.PodeMudarLimiteDeFiado)).Succeeded;
        return Page();
    }

    /// <summary>Nulo quando falta algo. Um limite enviado por quem não pode mudá-lo é ignorado.</summary>
    protected async Task<DadosDoCliente?> LerAsync()
    {
        var podeMudar = (await permissoes.AuthorizeAsync(User, Politicas.PodeMudarLimiteDeFiado)).Succeeded;
        if (podeMudar && ModelState.IsValid && Limite is null)
            ModelState.AddModelError("", "Informe o limite de fiado. Use 0 para não vender fiado.");
        return ModelState.IsValid ? new(Nome, Telefone, Endereco, podeMudar ? Limite : null, Ativo) : null;
    }
}
