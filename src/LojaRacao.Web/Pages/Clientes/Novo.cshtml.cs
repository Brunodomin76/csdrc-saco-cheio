using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaRacao.Web.Pages.Clientes;

[Authorize(Policy = Politicas.PodeCuidarDeClientes)]
public class NovoModel(ServicoDeClientes clientes, IAuthorizationService permissoes) : FormularioDeCliente(clientes, permissoes)
{
    public Task<IActionResult> OnGetAsync()
    {
        Limite = 0;
        return MostrarAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Ativo = true;
        if (await LerAsync() is { } dados)
        {
            var (id, erro) = await Clientes.CriarAsync(dados);
            if (id is not null)
            {
                TempData["Aviso"] = $"{Nome.Trim()} foi salvo. Se tiver pet, cadastre a ração para receber os avisos.";
                return RedirectToPage("/Clientes/Detalhe", new { id });
            }
            ModelState.AddModelError("", erro!);
        }
        return await MostrarAsync();
    }
}
