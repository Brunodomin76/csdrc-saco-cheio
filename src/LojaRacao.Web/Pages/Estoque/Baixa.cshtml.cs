using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Estoque;

[Authorize(Policy = Politicas.PodeMovimentarEstoque)]
public class BaixaModel(ServicoDeEstoque estoque, ServicoDaLoja loja, IAuthorizationService permissoes) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public long Id { get; set; }

    [BindProperty, Required(ErrorMessage = "Informe a quantidade.")]
    public decimal? Quantidade { get; set; }

    [BindProperty, Required(ErrorMessage = "Escreva a justificativa.")]
    public string Justificativa { get; set; } = "";

    public Lote Lote { get; private set; } = null!;
    public Produto Produto { get; private set; } = null!;
    public bool PodeVerCusto { get; private set; }
    public string? QuantidadeNaTela { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await CarregarAsync()) return NotFound();
        // Vencido sai inteiro. Em lote bom, a pessoa diz quanto se perdeu.
        if (Lote.Validade < await loja.HojeAsync())
            QuantidadeNaTela = Medida.Mostrar(Lote.Saldo, Produto.Unidade).ToString("0.###");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (ModelState.IsValid)
        {
            var r = await estoque.DarBaixaAsync(Id, Quantidade!.Value, Justificativa);
            if (r is null) return NotFound();
            if (r.Ok)
            {
                TempData["Aviso"] = "Baixa registrada.";
                return RedirectToPage("/Estoque/Index");
            }
            ModelState.AddModelError("", r.Erro!);
        }
        // Outra pessoa pode ter zerado o lote enquanto esta tela estava aberta.
        if (!await CarregarAsync()) return NotFound();
        QuantidadeNaTela = ModelState[nameof(Quantidade)]?.AttemptedValue;
        return Page();
    }

    private async Task<bool> CarregarAsync()
    {
        if (await estoque.ObterLoteAsync(Id) is not { } achado) return false;
        (Lote, Produto) = achado;
        PodeVerCusto = (await permissoes.AuthorizeAsync(User, Politicas.PodeVerCustos)).Succeeded;
        return true;
    }
}
