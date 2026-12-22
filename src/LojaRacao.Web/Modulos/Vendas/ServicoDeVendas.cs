using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Vendas;

/// <summary>
/// Uma linha do carrinho. <paramref name="Quantidade"/> em unidades ou gramas ou, a granel, o <paramref name="Valor"/>
/// em reais que a pessoa pediu. Preço não faz parte: quem manda é o cadastro (regra V3).
/// </summary>
public record ItemPedido(long ProdutoId, int? Quantidade, decimal? Valor = null);

public record Pedido(Guid Chave, IReadOnlyList<ItemPedido> Itens, decimal Desconto, string Pagamento);

/// <param name="Repetida">A chave já tinha sido usada: esta é a venda criada antes.</param>
public record VendaConcluida(long Id, decimal Total, bool Repetida);

public record ItemVendido(string Produto, string Unidade, int Quantidade, decimal Preco, decimal Total);

public record VendaDetalhada(Venda Venda, string Pessoa, IReadOnlyList<ItemVendido> Itens)
{
    public decimal Subtotal => Itens.Sum(i => i.Total);
}

/// <summary>Bloqueios sempre na ordem da seção 7: caixa, venda e lotes.</summary>
public class ServicoDeVendas(
    LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio,
    ServicoDaLoja loja, ServicoDeCaixa caixas, ServicoDeEstoque estoque)
{
    private const int MaximoDeItens = 200;

    /// <param name="passaDoLimite">Se quem vende pode dar desconto acima do limite da loja.</param>
    public async Task<(VendaConcluida? Venda, string? Erro)> ConcluirAsync(Pedido pedido, bool passaDoLimite)
    {
        if (pedido.Chave == Guid.Empty) return (null, "Atualize a página e tente de novo.");
        if (pedido.Itens.Count == 0) return (null, "Escolha pelo menos um produto.");
        if (pedido.Itens.Count > MaximoDeItens) return (null, $"Uma venda leva até {MaximoDeItens} itens. Divida em duas.");
        if (!Meios.Rotulos.ContainsKey(pedido.Pagamento)) return (null, "Escolha a forma de pagamento.");
        if (!Medida.EhDinheiro(pedido.Desconto)) return (null, "Confira o valor do desconto.");

        VendaConcluida? concluida = null;
        try
        {
            var r = await db.EmTransacaoAsync(async () =>
            {
                (concluida, var erro) = await ConcluirNaTransacaoAsync(pedido, passaDoLimite);
                return erro is null ? Resultado.Sucesso : Resultado.Falha(erro);
            });
            return (r!.Ok ? concluida : null, r.Erro);
        }
        catch (DbUpdateException e) when (e.Repetiu(LojaContexto.ChaveDaVenda))
        {
            db.ChangeTracker.Clear();
            return (await JaConcluidaAsync(pedido.Chave), null);
        }
    }

    private async Task<(VendaConcluida?, string?)> ConcluirNaTransacaoAsync(Pedido pedido, bool passaDoLimite)
    {
        // Antes do caixa: quem repete o envio depois do fechamento recebe a venda que já fez.
        if (await JaConcluidaAsync(pedido.Chave) is { } antes) return (antes, null);
        if (await caixas.BloquearAbertoParaVendaAsync() is not { } caixa) return (null, ServicoDeCaixa.Fechado);

        long[] ids = [.. pedido.Itens.Select(i => i.ProdutoId).Distinct().Order()];
        var lotes = (await estoque.BloquearLotesAsync(ids)).ToLookup(l => l.ProdutoId);
        // De novo: um envio igual pode ter terminado enquanto este esperava os lotes. Sem isto, o segundo
        // envio do último saco diria "sem estoque" para uma venda que deu certo.
        if (await JaConcluidaAsync(pedido.Chave) is { } agora) return (agora, null);

        var produtos = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Ativo).ToDictionaryAsync(p => p.Id);
        var hoje = await loja.HojeAsync();
        var venda = new Venda
        {
            LojaId = atual.Id!.Value, Chave = pedido.Chave, CriadaEm = relogio.GetUtcNow(), UsuarioId = atual.Pessoa,
            CaixaId = caixa.Id, Desconto = pedido.Desconto, Pagamento = pedido.Pagamento,
        };
        db.Vendas.Add(venda);

        foreach (var pedidoDoItem in pedido.Itens)
        {
            if (!produtos.TryGetValue(pedidoDoItem.ProdutoId, out var produto))
                return (null, "Um dos produtos não está mais à venda. Atualize a página.");
            if (QuantidadeDe(pedidoDoItem, produto) is not { } quantidade)
                return (null, $"Confira a quantidade de {produto.Nome}.");

            var item = new VendaItem
            {
                LojaId = venda.LojaId, ProdutoId = produto.Id, Quantidade = quantidade, Preco = produto.Preco,
                Total = Medida.Valor(quantidade, produto.Unidade, produto.Preco),
            };
            venda.Itens.Add(item);
            var disponivel = ServicoDeEstoque.Disponivel(lotes[produto.Id], hoje);
            if (estoque.Consumir(lotes[produto.Id], quantidade, hoje, TiposDeMovimento.Venda, item) is not { } consumos)
                return (null, disponivel == 0
                    ? $"Não há mais {produto.Nome} em estoque."
                    : $"Só há {Medida.Texto(disponivel, produto.Unidade)} de {produto.Nome}.");
            item.CustoTotal = Medida.Centavos(consumos.Sum(c => Medida.Mostrar(c.Quantidade, produto.Unidade) * c.Lote.Custo));
        }

        var subtotal = venda.Itens.Sum(i => i.Total);
        if (pedido.Desconto > subtotal) return (null, "O desconto não pode passar do total da venda.");
        var limite = (await loja.ObterAsync()).DescontoMaxPct;
        if (!passaDoLimite && pedido.Desconto > subtotal * limite / 100m)
            return (null, $"Desconto acima de {limite:0.##}% precisa da Gerência.");
        venda.Total = subtotal - pedido.Desconto;
        if (!Medida.EhDinheiro(venda.Total)) return (null, "O total passou do máximo de uma venda. Divida em duas.");

        await db.SaveChangesAsync();
        // Venda com 100% de desconto não movimenta o caixa.
        if (venda.Total > 0) caixas.Movimentar(caixa.Id, venda.Pagamento, venda.Total, $"Venda {venda.Id}", venda.Id);
        auditor.Registrar("Registrou venda", "venda", venda.Id,
            depois: new { venda.Total, venda.Desconto, venda.Pagamento, Itens = venda.Itens.Count });
        return (new(venda.Id, venda.Total, Repetida: false), null);
    }

    /// <summary>Regra V2. Nulo quando não serve para o produto.</summary>
    private static int? QuantidadeDe(ItemPedido item, Produto produto) => (item.Quantidade, item.Valor) switch
    {
        ({ } q, null) when q > 0 => q,
        (null, { } valor) when produto.Unidade == Unidades.Quilo => Medida.GramasPorValor(valor, produto.Preco),
        _ => null,
    };

    private Task<VendaConcluida?> JaConcluidaAsync(Guid chave) =>
        db.Vendas.Where(v => v.Chave == chave).Select(v => new VendaConcluida(v.Id, v.Total, true)).SingleOrDefaultAsync();

    /// <summary>Nulo quando não existe ou é de outra loja. Não leva o custo.</summary>
    public async Task<VendaDetalhada?> ObterAsync(long id)
    {
        if (await db.Vendas.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id) is not { } venda) return null;
        var itens = await (from i in db.ItensDeVenda
                           join p in db.Produtos on i.ProdutoId equals p.Id
                           where i.VendaId == id
                           orderby i.Id
                           select new ItemVendido(p.Nome, p.Unidade, i.Quantidade, i.Preco, i.Total)).ToListAsync();
        var pessoa = await db.Users.Where(u => u.Id == venda.UsuarioId).Select(u => u.Nome).SingleAsync();
        return new(venda, pessoa, itens);
    }

    /// <summary>Regra V8. Os itens voltam aos lotes de onde saíram e o valor sai do caixa que está aberto agora.</summary>
    public Task<Resultado?> EstornarAsync(long id, string justificativa) => db.EmTransacaoAsync(async () =>
    {
        // O caixa vem primeiro na ordem dos bloqueios, mas a falta da venda tem prioridade na resposta.
        var caixa = await caixas.BloquearAbertoAsync();
        var venda = await db.Vendas
            .FromSql($"SELECT * FROM venda WHERE loja_id = {atual.Id} AND id = {id} FOR UPDATE").SingleOrDefaultAsync();
        if (venda is null) return null;
        if (venda.EstornadaEm is not null) return Resultado.Falha("Esta venda já foi estornada.");
        if (caixa is null) return Resultado.Falha(ServicoDeCaixa.Fechado);
        justificativa = justificativa.Trim();
        if (justificativa.Length < ServicoDeEstoque.MinimoDaJustificativa)
            return Resultado.Falha($"Escreva a justificativa com pelo menos {ServicoDeEstoque.MinimoDaJustificativa} caracteres.");
        if (venda.Pagamento == Meios.Dinheiro && await caixas.EsperadoAsync(caixa) is var gaveta && gaveta < venda.Total)
            return Resultado.Falha($"Há só {gaveta:C} em dinheiro no caixa, e o estorno devolve {venda.Total:C}.");

        await estoque.DevolverAsync(await db.ItensDeVenda.Where(i => i.VendaId == id).ToListAsync());
        if (venda.Total > 0) caixas.Movimentar(caixa.Id, venda.Pagamento, -venda.Total, $"Estorno da venda {id}", id);
        venda.EstornadaEm = relogio.GetUtcNow();
        venda.EstornoMotivo = justificativa;
        auditor.Registrar("Estornou venda", "venda", id,
            depois: new { venda.Total, venda.Pagamento, CaixaId = caixa.Id }, justificativa: justificativa);
        return Resultado.Sucesso;
    });
}
