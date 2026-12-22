using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaRacao.Web.Pages.Estoque;

[Authorize(Policy = Politicas.PodeEditarProdutos)]
public class NovoProdutoModel(ServicoDeProdutos produtos) : FormularioDeProduto(produtos)
{
    public Task OnGetAsync() => PrepararAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        Ativo = true;
        if (await SalvarAsync(async dados => await Produtos.CriarAsync(dados)) is { } resposta) return resposta;
        await PrepararAsync();
        return Page();
    }
}
