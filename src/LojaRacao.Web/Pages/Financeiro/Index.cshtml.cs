using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Financeiro;

[Authorize(Policy = Politicas.PodeVerFinanceiro)]
public class IndexModel(ServicoDeResultado resultado, ServicoDeContas contas) : PageModel
{
    public ResultadoDoPeriodo Resultado { get; private set; } = null!;
    public List<ContaNaLista> APagar { get; private set; } = [];
    public List<ContaNaLista> AReceber { get; private set; } = [];

    public Task OnGetAsync() => CarregarAsync();

    public async Task<IActionResult> OnPostPagarAsync(long contaId) =>
        await ResponderAsync(await contas.PagarAsync(contaId), "Conta paga.");

    public async Task<IActionResult> OnPostReceberAsync(long contaId, string? meio) =>
        await ResponderAsync(await contas.ReceberAsync(null, contaId, meio ?? ""), "Fiado recebido. O valor entrou no caixa.");

    public static decimal Soma(IEnumerable<ContaNaLista> contas) => contas.Where(c => c.Aberta).Sum(c => c.Conta.Valor);

    public static string Situacao(ContaNaLista c) => !c.Aberta
        ? c.Conta.Tipo == TiposDeConta.Pagar ? "Paga hoje" : "Recebida hoje"
        : c.DiasParaVencer switch
        {
            -1 => "Atrasada há 1 dia",
            < 0 => $"Atrasada há {-c.DiasParaVencer} dias",
            0 => "Vence hoje",
            _ => $"Vence em {c.Conta.Vencimento:dd/MM/yyyy}",
        };

    private async Task<IActionResult> ResponderAsync(Resultado? r, string aviso)
    {
        if (r is null) return NotFound();
        if (r.Ok)
        {
            TempData["Aviso"] = aviso;
            return RedirectToPage(new { handler = "" });
        }
        ModelState.AddModelError("", r.Erro!);
        await CarregarAsync();
        return Page();
    }

    private async Task CarregarAsync()
    {
        Resultado = await resultado.ObterAsync();
        APagar = await contas.ListarAsync(TiposDeConta.Pagar);
        AReceber = await contas.ListarAsync(TiposDeConta.Receber);
    }
}
