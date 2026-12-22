using System.Text.Json;
using LojaRacao.Web.Infra;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Vender;

[Authorize(Policy = Politicas.PodeVender)]
public class IndexModel(
    ServicoDeVendas vendas, ServicoDeEstoque estoque, ServicoDeCaixa caixa, ServicoDeClientes clientes,
    LojaAtual atual, IAuthorizationService permissoes) : PageModel
{
    /// <summary>O que a tela envia. Desconto e valor vão como foram digitados, para o servidor ler e validar.</summary>
    public record Envio(Guid Chave, List<Linha>? Itens, string? Desconto, string? Pagamento, long? ClienteId, bool Entregar);

    /// <param name="Quantidade">Unidades ou gramas. Fica vazia quando a pessoa pediu por valor.</param>
    public record Linha(long ProdutoId, int? Quantidade, string? Valor);

    public bool CaixaAberto { get; private set; }
    public long PessoaId => atual.Pessoa;
    public List<ProdutoNaLista> Produtos { get; private set; } = [];

    public List<ClienteNaLista> Clientes { get; private set; } = [];
    public long? ClienteEscolhido { get; private set; }
    /// <summary>Itens da última compra do cliente, em JSON, para a tela montar o carrinho.</summary>
    public string? Repetir { get; private set; }

    public async Task OnGetAsync(long? cliente, bool repetir)
    {
        Clientes = [.. (await clientes.ListarAsync()).Where(c => c.Cliente.Ativo)];
        if (cliente is { } id && Clientes.Exists(c => c.Cliente.Id == id))
        {
            ClienteEscolhido = id;
            if (repetir)
                Repetir = JsonSerializer.Serialize((await clientes.UltimaCompraAsync(id)).Select(i => new { produtoId = i.ProdutoId, quantidade = i.Quantidade }));
        }
        CaixaAberto = await caixa.EstaAbertoAsync();
        Produtos = [.. (await estoque.ListarAsync()).Where(p => p.Produto.Ativo)];
    }

    public async Task<IActionResult> OnPostAsync([FromBody] Envio? envio)
    {
        if (!ModelState.IsValid || envio is null) return Recusar("Confira os itens e tente de novo.");

        var desconto = 0m;
        if (!string.IsNullOrWhiteSpace(envio.Desconto) && !LeitorDecimal.Ler(envio.Desconto, out desconto))
            return Recusar("Confira o desconto. Use vírgula antes dos centavos.");

        var itens = new List<ItemPedido>();
        foreach (var linha in envio.Itens ?? [])
        {
            decimal? valor = null;
            if (!string.IsNullOrWhiteSpace(linha.Valor))
            {
                if (!LeitorDecimal.Ler(linha.Valor, out var lido)) return Recusar("Confira o valor em reais. Use vírgula antes dos centavos.");
                valor = lido;
            }
            itens.Add(new(linha.ProdutoId, linha.Quantidade, valor));
        }

        var passaDoLimite = (await permissoes.AuthorizeAsync(User, Politicas.PodePassarDoDescontoLimite)).Succeeded;
        var (venda, erro) = await vendas.ConcluirAsync(new(envio.Chave, itens, desconto, envio.Pagamento ?? "", envio.ClienteId, envio.Entregar), passaDoLimite);
        return venda is null ? Recusar(erro!) : new JsonResult(venda);
    }

    private static BadRequestObjectResult Recusar(string erro) => new(new { erro });
}
