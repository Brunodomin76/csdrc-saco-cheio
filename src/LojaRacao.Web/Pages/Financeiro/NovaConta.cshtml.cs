using System.ComponentModel.DataAnnotations;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Financeiro;

[Authorize(Policy = Politicas.PodeVerFinanceiro)]
public class NovaContaModel(ServicoDeContas contas, ServicoDaLoja loja) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Informe para quem é a conta.")]
    public string Fornecedor { get; set; } = "";

    [BindProperty, Display(Name = "Descrição"), Required(ErrorMessage = "Informe a descrição da conta.")]
    public string Descricao { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Informe o valor.")]
    public decimal? Valor { get; set; }

    [BindProperty, Required(ErrorMessage = "Informe o vencimento.")]
    public DateOnly? Vencimento { get; set; }

    public async Task OnGetAsync() => Vencimento = (await loja.HojeAsync()).AddDays(30);

    public async Task<IActionResult> OnPostAsync()
    {
        if (ModelState.IsValid)
        {
            var r = await contas.LancarAsync(new(Fornecedor, Descricao, Valor!.Value, Vencimento!.Value));
            if (r.Ok)
            {
                TempData["Aviso"] = $"Conta de {Valor:C} para {Fornecedor.Trim()} lançada.";
                return RedirectToPage("/Financeiro/Index");
            }
            ModelState.AddModelError("", r.Erro!);
        }
        return Page();
    }
}
