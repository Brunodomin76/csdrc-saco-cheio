using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaRacao.Web.Pages.Estoque;

[Authorize(Policy = Politicas.PodeEditarProdutos)]
public class ProdutoModel(ServicoDeProdutos produtos) : FormularioDeProduto(produtos)
{
    public async Task<IActionResult> OnGetAsync(long id)
    {
        if (await Produtos.ObterAsync(id) is not { } p) return NotFound();
        (Nome, Categoria, Unidade, Preco, GranelId, Ativo) = (p.Nome, p.Categoria, p.Unidade, p.Preco, p.GranelId, p.Ativo);
        Minimo = Medida.Mostrar(p.Minimo, p.Unidade);
        PesoKg = p.PesoG is { } g ? Medida.Mostrar(g, Dados.Unidades.Quilo) : null;
        return await MostrarAsync();
    }

    public async Task<IActionResult> OnPostAsync(long id)
    {
        if (await Produtos.ObterAsync(id) is not { } p) return NotFound();
        Unidade = p.Unidade;
        return await SalvarAsync(dados => Produtos.AlterarAsync(id, dados)) ?? await MostrarAsync();
    }

    private async Task<IActionResult> MostrarAsync()
    {
        UnidadeFixa = true;
        await PrepararAsync();
        return Page();
    }
}
