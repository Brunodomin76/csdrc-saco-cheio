using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Estoque;

[Authorize(Policy = Politicas.PodeMovimentarEstoque)]
public class IndexModel(ServicoDeEstoque estoque, IAuthorizationService permissoes) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool Todos { get; set; }

    public bool PodeEditar { get; private set; }
    public List<ProdutoNaLista> Produtos { get; private set; } = [];

    public async Task OnGetAsync()
    {
        PodeEditar = (await permissoes.AuthorizeAsync(User, Politicas.PodeEditarProdutos)).Succeeded;
        Produtos = await estoque.ListarAsync(Todos && PodeEditar);
    }
}
