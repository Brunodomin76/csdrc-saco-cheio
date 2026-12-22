using System.ComponentModel.DataAnnotations;
using System.Globalization;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Estoque;

[Authorize(Policy = Politicas.PodeMovimentarEstoque)]
public class EntradaModel(ServicoDeEstoque estoque, ServicoDeProdutos produtos, ServicoDaLoja loja) : PageModel
{
    [BindProperty, Display(Name = "Produto"), Required(ErrorMessage = "Escolha o produto.")]
    public long? ProdutoId { get; set; }

    [BindProperty, Required(ErrorMessage = "Informe a quantidade.")]
    public decimal? Quantidade { get; set; }

    [BindProperty, Required(ErrorMessage = "Informe o custo.")]
    public decimal? Custo { get; set; }

    [BindProperty, Required(ErrorMessage = "Informe o lote.")]
    public string Lote { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe a validade.")]
    public DateOnly? Validade { get; set; }

    public List<Produto> Produtos { get; private set; } = [];
    public string PrimeiraValidade { get; private set; } = "";

    public Task OnGetAsync() => PrepararAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        if (ModelState.IsValid)
        {
            var r = await estoque.RegistrarEntradaAsync(ProdutoId!.Value, Quantidade!.Value, Custo!.Value, Lote, Validade!.Value);
            if (r is null) return NotFound();
            if (r.Ok)
            {
                TempData["Aviso"] = $"Entrada registrada no lote {Lote.Trim().ToUpperInvariant()}.";
                return RedirectToPage("/Estoque/Index");
            }
            ModelState.AddModelError("", r.Erro!);
        }
        await PrepararAsync();
        return Page();
    }

    private async Task PrepararAsync()
    {
        Produtos = await produtos.AtivosAsync();
        PrimeiraValidade = (await loja.HojeAsync()).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
