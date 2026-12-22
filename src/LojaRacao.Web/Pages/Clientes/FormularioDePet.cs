using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Clientes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Clientes;

/// <summary>Campos iguais no cadastro e na edição. Cada página declara a própria permissão.</summary>
public abstract class FormularioDePet(ServicoDeClientes clientes) : PageModel
{
    protected ServicoDeClientes Clientes { get; } = clientes;

    [BindProperty, Required(ErrorMessage = "Informe o nome do pet.")]
    public string Nome { get; set; } = "";

    [BindProperty]
    public string? Especie { get; set; } = ServicoDeClientes.Especies[0];

    [BindProperty, Display(Name = "Ração")]
    public long? ProdutoId { get; set; }

    [BindProperty, Display(Name = "Consumo por dia")]
    public decimal? ConsumoG { get; set; }

    [BindProperty, Display(Name = "Última compra")]
    public decimal? UltimaQtdKg { get; set; }

    [BindProperty, Display(Name = "Data da última compra"), DataType(DataType.Date)]
    public DateOnly? UltimaCompra { get; set; }

    public string Cliente { get; private set; } = "";
    public List<Produto> Racoes { get; private set; } = [];

    protected async Task<IActionResult> MostrarAsync(long id)
    {
        if (await Clientes.ObterAsync(id) is not { } detalhe) return NotFound();
        Cliente = detalhe.Cliente.Nome;
        Racoes = await Clientes.RacoesParaEscolherAsync(ProdutoId);
        return Page();
    }

    protected async Task<IActionResult> SalvarAsync(long id, long? petId)
    {
        if (ModelState.IsValid)
        {
            var r = await Clientes.SalvarPetAsync(id, petId, new(Nome, Especie ?? "", ProdutoId, ConsumoG, UltimaQtdKg, UltimaCompra));
            if (r is null) return NotFound();
            if (r.Ok)
            {
                TempData["Aviso"] = $"{Nome.Trim()} foi salvo.";
                return RedirectToPage("/Clientes/Detalhe", new { id });
            }
            ModelState.AddModelError("", r.Erro!);
        }
        return await MostrarAsync(id);
    }
}
