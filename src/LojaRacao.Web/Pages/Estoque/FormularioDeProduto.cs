using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Estoque;

/// <summary>Campos iguais no cadastro e na edição. Cada página declara a própria permissão.</summary>
public abstract class FormularioDeProduto(ServicoDeProdutos produtos) : PageModel
{
    protected ServicoDeProdutos Produtos { get; } = produtos;

    [BindProperty, Required(ErrorMessage = "Informe o nome.")]
    public string Nome { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe a categoria.")]
    public string Categoria { get; set; } = "";

    [BindProperty]
    public string? Unidade { get; set; } = Unidades.Unidade;

    [BindProperty, Display(Name = "Preço"), Required(ErrorMessage = "Informe o preço.")]
    public decimal? Preco { get; set; }

    [BindProperty, Display(Name = "Estoque mínimo"), Required(ErrorMessage = "Informe o estoque mínimo. Use 0 se não quiser aviso.")]
    public decimal? Minimo { get; set; } = 0;

    [BindProperty, Display(Name = "Peso da embalagem")]
    public decimal? PesoKg { get; set; }

    [BindProperty]
    public long? GranelId { get; set; }

    [BindProperty]
    public bool Ativo { get; set; } = true;

    public bool UnidadeFixa { get; protected set; }
    public List<Produto> Granel { get; private set; } = [];
    public List<string> Categorias { get; private set; } = [];

    protected async Task PrepararAsync()
    {
        Categorias = await Produtos.CategoriasAsync();
        Granel = [.. (await Produtos.AtivosAsync()).Where(p => p.Unidade == Unidades.Quilo)];
        // Um granel desativado continua na lista de quem já aponta para ele, para salvar sem desfazer a ligação.
        if (GranelId is { } id && Granel.TrueForAll(g => g.Id != id) && await Produtos.ObterAsync(id) is { } atual) Granel.Add(atual);
    }

    /// <summary>Nulo quando o envio tem erro para mostrar.</summary>
    protected async Task<IActionResult?> SalvarAsync(Func<DadosDoProduto, Task<Resultado?>> salvar)
    {
        if (!ModelState.IsValid) return null;
        var r = await salvar(new(Nome, Categoria, Unidade ?? "", Preco!.Value, Minimo!.Value, PesoKg, GranelId, Ativo));
        if (r is null) return NotFound();
        if (!r.Ok)
        {
            ModelState.AddModelError("", r.Erro!);
            return null;
        }
        TempData["Aviso"] = $"{Nome.Trim()} foi salvo.";
        return RedirectToPage("/Estoque/Index");
    }
}
