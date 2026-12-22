using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Financeiro;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Clientes;

[Authorize(Policy = Politicas.PodeCuidarDeClientes)]
public class DetalheModel(
    ServicoDeClientes clientes, ServicoDeContas contas, ServicoDaLoja loja, IAuthorizationService permissoes) : PageModel
{
    public ClienteDetalhado Detalhe { get; private set; } = null!;
    public DateOnly Hoje { get; private set; }
    public string? Mensagem { get; private set; }
    public bool PodeReceber { get; private set; }

    public Task<IActionResult> OnGetAsync(long id) => MostrarAsync(id);

    public async Task<IActionResult> OnPostReceberAsync(long id, long contaId, string? meio)
    {
        if (!(await permissoes.AuthorizeAsync(User, Politicas.PodeReceberFiado)).Succeeded) return Forbid();
        var r = await contas.ReceberAsync(id, contaId, meio ?? "");
        if (r is null) return NotFound();
        if (r.Ok)
        {
            TempData["Aviso"] = "Fiado recebido. O valor entrou no caixa.";
            return RedirectToPage(new { id, handler = "" });
        }
        ModelState.AddModelError("", r.Erro!);
        return await MostrarAsync(id);
    }

    private async Task<IActionResult> MostrarAsync(long id)
    {
        if (await clientes.ObterAsync(id) is not { } detalhe) return NotFound();
        Detalhe = detalhe;
        Hoje = await loja.HojeAsync();
        Mensagem = Aviso.Montar(detalhe.Cliente.Nome, detalhe.Cliente.Endereco is not null, detalhe.Pets);
        PodeReceber = (await permissoes.AuthorizeAsync(User, Politicas.PodeReceberFiado)).Succeeded;
        return Page();
    }
}
