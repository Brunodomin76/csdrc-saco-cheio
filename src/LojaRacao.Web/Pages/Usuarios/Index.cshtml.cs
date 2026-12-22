using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Usuarios;

[Authorize(Policy = Politicas.PodeGerenciarUsuarios)]
public class IndexModel(ServicoDeAcessos acessos) : PageModel
{
    public List<Pessoa> Pessoas { get; private set; } = [];

    public async Task OnGetAsync() => Pessoas = await acessos.ListarAsync();
}
