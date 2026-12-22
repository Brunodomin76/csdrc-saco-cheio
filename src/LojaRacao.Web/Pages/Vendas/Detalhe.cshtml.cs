using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Vendas;

[Authorize(Policy = Politicas.PodeVender)]
public class DetalheModel(ServicoDeVendas vendas, ServicoDaLoja loja, IAuthorizationService permissoes) : PageModel
{
    private TimeZoneInfo fuso = TimeZoneInfo.Utc;

    public VendaDetalhada Detalhe { get; private set; } = null!;
    public string Loja { get; private set; } = "";
    public bool PodeEstornar { get; private set; }
    public string? Justificativa { get; private set; }
    public string? Aviso { get; private set; }

    /// <param name="aviso">Vem da tela de venda, quando o que aparece aqui pode surpreender quem vendeu.</param>
    public async Task<IActionResult> OnGetAsync(long id, string? aviso)
    {
        Aviso = aviso switch
        {
            "repetida" => "Esta venda já estava registrada. Confira os itens antes de entregar.",
            "total" => "O preço mudou enquanto a tela estava aberta. Cobre o total abaixo.",
            _ => null,
        };
        return await MostrarAsync(id);
    }

    public async Task<IActionResult> OnPostAsync(long id, string? justificativa)
    {
        if (!(await permissoes.AuthorizeAsync(User, Politicas.PodeEstornar)).Succeeded) return Forbid();

        var r = await vendas.EstornarAsync(id, justificativa ?? "");
        if (r is null) return NotFound();
        if (r.Ok)
        {
            TempData["Aviso"] = "Venda estornada. Os itens voltaram ao estoque.";
            return RedirectToPage(new { id });
        }
        ModelState.AddModelError("", r.Erro!);
        Justificativa = justificativa;
        return await MostrarAsync(id);
    }

    public string Hora(DateTimeOffset quando) => TimeZoneInfo.ConvertTime(quando, fuso).ToString("dd/MM/yyyy HH:mm");

    private async Task<IActionResult> MostrarAsync(long id)
    {
        if (await vendas.ObterAsync(id) is not { } detalhe) return NotFound();
        Detalhe = detalhe;
        Loja = (await loja.ObterAsync()).Nome;
        fuso = await loja.FusoAsync();
        PodeEstornar = (await permissoes.AuthorizeAsync(User, Politicas.PodeEstornar)).Succeeded;
        return Page();
    }
}
