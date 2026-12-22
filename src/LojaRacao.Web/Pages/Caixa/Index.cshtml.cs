using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.ComponentModel.DataAnnotations;

namespace LojaRacao.Web.Pages.Caixa;

[Authorize(Policy = Politicas.PodeVender)]
public class IndexModel(ServicoDeCaixa caixa, ServicoDaLoja loja) : PageModel
{
    private TimeZoneInfo fuso = TimeZoneInfo.Utc;

    public ResumoDoCaixa? Resumo { get; private set; }

    public Task OnGetAsync() => CarregarAsync();

    public async Task<IActionResult> OnGetVendaAsync(long? numero)
    {
        if (numero is { } id) return Redirect($"/vendas/{id}");
        if (ModelState.IsValid) ModelState.AddModelError("", "Informe o número da venda.");
        await CarregarAsync();
        return Page();
    }

    public Task<IActionResult> OnPostAbrirAsync([Display(Name = "Troco inicial")] decimal? inicial) => ResponderAsync(
        inicial is { } v ? async () => await caixa.AbrirAsync(v) : null,
        "Informe o troco inicial. Use 0 se não houver.", "Caixa aberto.");

    public Task<IActionResult> OnPostRetirarAsync(long caixaId, [Display(Name = "Valor")] decimal? valor, string? motivo) => ResponderAsync(
        valor is { } v ? () => caixa.RetirarAsync(caixaId, v, motivo ?? "") : null,
        "Informe o valor da retirada.", "Retirada registrada.");

    public Task<IActionResult> OnPostFecharAsync(long caixaId, [Display(Name = "Dinheiro contado")] decimal? contado) => ResponderAsync(
        contado is { } v ? () => caixa.FecharAsync(caixaId, v) : null,
        "Informe o dinheiro contado.", "Caixa fechado.");

    /// <summary>O que a pessoa digitou, para não perder quando o envio volta com erro.</summary>
    public string? Digitado(string campo) => ModelState[campo]?.AttemptedValue;

    public string Hora(DateTimeOffset quando) => TimeZoneInfo.ConvertTime(quando, fuso).ToString("dd/MM HH:mm");

    private async Task<IActionResult> ResponderAsync(Func<Task<Resultado?>>? operacao, string falta, string aviso)
    {
        if (ModelState.IsValid)
        {
            if (operacao is null) ModelState.AddModelError("", falta);
            else
            {
                var r = await operacao();
                if (r is null) return NotFound();
                if (r.Ok)
                {
                    TempData["Aviso"] = aviso;
                    return RedirectToPage(new { handler = "" });
                }
                ModelState.AddModelError("", r.Erro!);
            }
        }
        await CarregarAsync();
        return Page();
    }

    private async Task CarregarAsync()
    {
        Resumo = await caixa.ObterAsync();
        fuso = await loja.FusoAsync();
    }
}
