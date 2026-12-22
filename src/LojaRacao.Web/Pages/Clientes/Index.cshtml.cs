using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Clientes;

[Authorize(Policy = Politicas.PodeCuidarDeClientes)]
public class IndexModel(ServicoDeClientes clientes) : PageModel
{
    public List<ClienteNaLista> Clientes { get; private set; } = [];
    public bool Todos { get; private set; }

    public async Task OnGetAsync(bool todos)
    {
        Todos = todos;
        Clientes = await clientes.ListarAsync(todos);
    }
}
