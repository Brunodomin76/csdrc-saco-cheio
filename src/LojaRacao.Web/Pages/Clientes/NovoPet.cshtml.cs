using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaRacao.Web.Pages.Clientes;

[Authorize(Policy = Politicas.PodeCuidarDeClientes)]
public class NovoPetModel(ServicoDeClientes clientes) : FormularioDePet(clientes)
{
    public Task<IActionResult> OnGetAsync(long id) => MostrarAsync(id);

    public Task<IActionResult> OnPostAsync(long id) => SalvarAsync(id, null);
}
