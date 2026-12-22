using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaRacao.Web.Pages.Clientes;

[Authorize(Policy = Politicas.PodeCuidarDeClientes)]
public class EditarModel(ServicoDeClientes clientes, IAuthorizationService permissoes) : FormularioDeCliente(clientes, permissoes)
{
    public async Task<IActionResult> OnGetAsync(long id)
    {
        if (await Clientes.ObterAsync(id) is not { Cliente: var c }) return NotFound();
        (Nome, Telefone, Endereco, Limite, Ativo, Editando) = (c.Nome, c.Telefone, c.Endereco, c.Limite, c.Ativo, true);
        return await MostrarAsync();
    }

    public async Task<IActionResult> OnPostAsync(long id)
    {
        if (await LerAsync() is { } dados)
        {
            var r = await Clientes.AlterarAsync(id, dados);
            if (r is null) return NotFound();
            if (r.Ok)
            {
                TempData["Aviso"] = $"{Nome.Trim()} foi salvo.";
                return RedirectToPage("/Clientes/Detalhe", new { id });
            }
            ModelState.AddModelError("", r.Erro!);
        }
        if (await Clientes.ObterAsync(id) is not { Cliente: var c }) return NotFound();
        Limite ??= c.Limite;
        Editando = true;
        return await MostrarAsync();
    }
}
