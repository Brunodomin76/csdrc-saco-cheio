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

    [BindProperty]
    public bool Pagar { get; set; }

    [BindProperty]
    public string? Fornecedor { get; set; }

    [BindProperty]
    public DateOnly? Vencimento { get; set; }

    public List<Produto> Produtos { get; private set; } = [];
    public string PrimeiraValidade { get; private set; } = "";

    public async Task OnGetAsync()
    {
        Pagar = true;
        Vencimento = (await loja.HojeAsync()).AddDays(30);
        await PrepararAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Pagar && string.IsNullOrWhiteSpace(Fornecedor))
            ModelState.AddModelError("", "Informe o fornecedor ou desmarque a conta a pagar.");
        if (Pagar && Vencimento is null && ModelState[nameof(Vencimento)] is not { Errors.Count: > 0 })
            ModelState.AddModelError("", "Informe o vencimento da conta.");
        if (ModelState.IsValid)
        {
            var pagar = Pagar ? new CompraAPagar(Fornecedor!, Vencimento!.Value) : null;
            var r = await estoque.RegistrarEntradaAsync(ProdutoId!.Value, Quantidade!.Value, Custo!.Value, Lote, Validade!.Value, pagar);
            if (r is null) return NotFound();
            if (r.Ok)
            {
                TempData["Aviso"] = $"Entrada registrada no lote {Lote.Trim().ToUpperInvariant()}." + (Pagar ? " A conta a pagar foi lançada." : "");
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
