using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LojaRacao.Web.Pages.Clientes;

[Authorize(Policy = Politicas.PodeCuidarDeClientes)]
public class PetModel(ServicoDeClientes clientes) : FormularioDePet(clientes)
{
    public async Task<IActionResult> OnGetAsync(long id, long petId)
    {
        if ((await Clientes.ObterAsync(id))?.Pets.SingleOrDefault(p => p.Pet.Id == petId) is not { Pet: var p }) return NotFound();
        (Nome, Especie, ProdutoId, ConsumoG, UltimaCompra) = (p.Nome, p.Especie, p.ProdutoId, p.ConsumoGDia, p.UltimaCompra);
        UltimaQtdKg = p.UltimaQtdG is { } g ? Medida.Mostrar(g, Unidades.Quilo) : null;
        return await MostrarAsync(id);
    }

    public Task<IActionResult> OnPostAsync(long id, long petId) => SalvarAsync(id, petId);
}
