using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Clientes;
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

public record Pedido(Guid Chave, IReadOnlyList<ItemPedido> Itens, decimal Desconto, string Pagamento,
    long? ClienteId = null, bool Entregar = false);

/// <param name="Repetida">A chave já tinha sido usada: esta é a venda criada antes.</param>
public record VendaConcluida(long Id, decimal Total, bool Repetida);

public record ItemVendido(string Produto, string Unidade, int Quantidade, decimal Preco, decimal Total);

/// <summary>Uma linha da lista de vendas, sem custo.</summary>
public record VendaNaLista(long Id, DateTimeOffset CriadaEm, string Pagamento, decimal Total, bool Estornada);

/// <param name="Recebido">O que está no caixa por esta venda, por meio. Vazio depois do estorno.</param>
public record VendaDetalhada(Venda Venda, string Pessoa, IReadOnlyList<ItemVendido> Itens,
    string? Cliente, Entrega? Entrega, ContaFinanceira? Conta, IReadOnlyDictionary<string, decimal> Recebido);

/// <summary>Bloqueios sempre na ordem da seção 7: caixa, cliente, venda, entrega, conta e lotes.</summary>
public class ServicoDeVendas(
    LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio,
    ServicoDaLoja loja, ServicoDeCaixa caixas, ServicoDeEstoque estoque, ServicoDeClientes clientes)
{
    private const int MaximoDeItens = 200;

    /// <param name="passaDoLimite">Se quem vende pode dar desconto acima do limite da loja.</param>
    public async Task<(VendaConcluida? Venda, string? Erro)> ConcluirAsync(Pedido pedido, bool passaDoLimite)
    {
        if (pedido.Chave == Guid.Empty) return (null, "Atualize a página e tente de novo.");
        if (pedido.Itens.Count == 0) return (null, "Escolha pelo menos um produto.");
        if (pedido.Itens.Count > MaximoDeItens) return (null, $"Uma venda leva até {MaximoDeItens} itens. Divida em duas.");
        if (!Pagamentos.Rotulos.ContainsKey(pedido.Pagamento)) return (null, "Escolha a forma de pagamento.");
        if (pedido.ClienteId is null && pedido.Entregar) return (null, "Escolha o cliente para fazer a entrega.");
        if (pedido.ClienteId is null && pedido.Pagamento == Pagamentos.Fiado) return (null, "Escolha o cliente para vender fiado.");
        if (pedido.Pagamento == Pagamentos.NaEntrega && !pedido.Entregar) return (null, "Marque Entregar em casa para receber na entrega.");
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
        Cliente? cliente = null;
        if (pedido.ClienteId is { } clienteId)
        {
            cliente = await clientes.BloquearAsync(clienteId);
            if (cliente is not { Ativo: true }) return (null, "Este cliente não está mais disponível. Atualize a página.");
            if (pedido.Entregar && cliente.Endereco is null) return (null, $"Cadastre o endereço de {cliente.Nome} para fazer a entrega.");
        }

        long[] ids = [.. pedido.Itens.Select(i => i.ProdutoId).Distinct().Order()];
        var lotes = (await estoque.BloquearLotesAsync(ids)).ToLookup(l => l.ProdutoId);
        // De novo: um envio igual pode ter terminado enquanto este esperava os bloqueios. Sem isto, o segundo
        // envio do último saco diria "sem estoque" para uma venda que deu certo.
        if (await JaConcluidaAsync(pedido.Chave) is { } agora) return (agora, null);

        var produtos = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Ativo).ToDictionaryAsync(p => p.Id);
        var hoje = await loja.HojeAsync();
        var venda = new Venda
        {
            LojaId = atual.Id!.Value, Chave = pedido.Chave, CriadaEm = relogio.GetUtcNow(), UsuarioId = atual.Pessoa,
            CaixaId = caixa.Id, ClienteId = cliente?.Id, Desconto = pedido.Desconto, Pagamento = pedido.Pagamento,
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
        var configuracao = await loja.ObterAsync();
        var limite = configuracao.DescontoMaxPct;
        if (!passaDoLimite && pedido.Desconto > subtotal * limite / 100m)
            return (null, $"Desconto acima de {limite:0.##}% precisa da Gerência.");
        venda.Total = subtotal - pedido.Desconto;
        if (!Medida.EhDinheiro(venda.Total)) return (null, "O total passou do máximo de uma venda. Divida em duas.");

        if (venda.Pagamento == Pagamentos.Fiado && await PassaDoLimiteAsync(cliente!, venda.Total) is { } semLimite) return (null, semLimite);

        await db.SaveChangesAsync();
        // Venda com 100% de desconto não movimenta o caixa nem vira dívida.
        if (venda.Total > 0 && Meios.Rotulos.ContainsKey(venda.Pagamento))
            caixas.Movimentar(caixa.Id, venda.Pagamento, venda.Total, $"Venda {venda.Id}", venda.Id);
        if (venda.Total > 0 && venda.Pagamento == Pagamentos.Fiado)
            db.Contas.Add(new ContaFinanceira
            {
                Tipo = TiposDeConta.Receber, ClienteId = cliente!.Id, VendaId = venda.Id, Descricao = $"Venda {venda.Id}",
                Valor = venda.Total, Vencimento = hoje.AddDays(configuracao.PrazoFiadoDias),
            });
        if (pedido.Entregar) db.Entregas.Add(new Entrega { VendaId = venda.Id, Endereco = cliente!.Endereco! });
        if (cliente is not null) await clientes.RegistrarCompraAsync(cliente.Id, GramasPorProduto(venda.Itens, produtos), hoje);
        auditor.Registrar("Registrou venda", "venda", venda.Id,
            depois: new { venda.Total, venda.Desconto, venda.Pagamento, Itens = venda.Itens.Count, venda.ClienteId, pedido.Entregar });
        return (new(venda.Id, venda.Total, Repetida: false), null);
    }

    /// <summary>Regra F1, com o cliente já bloqueado.</summary>
    private async Task<string?> PassaDoLimiteAsync(Cliente cliente, decimal total)
    {
        if (cliente.Limite == 0) return $"{cliente.Nome} não tem limite de fiado. Peça à Gerência ou escolha outro pagamento.";
        var disponivel = cliente.Limite - await clientes.DeveAsync(cliente.Id);
        return total > disponivel ? $"Passa do limite de fiado. Disponível: {Math.Max(0, disponivel):C}." : null;
    }

    /// <summary>Só os produtos com peso conhecido, para a estimativa da ração.</summary>
    private static Dictionary<long, long> GramasPorProduto(IEnumerable<VendaItem> itens, Dictionary<long, Produto> produtos) =>
        itens.GroupBy(i => produtos[i.ProdutoId])
            .Where(g => g.Key.Unidade == Unidades.Quilo || g.Key.PesoG is not null)
            .ToDictionary(g => g.Key.Id, g => g.Sum(i => (long)i.Quantidade) * (g.Key.Unidade == Unidades.Quilo ? 1 : g.Key.PesoG!.Value));

    /// <summary>Regra V2. Nulo quando não serve para o produto.</summary>
    private static int? QuantidadeDe(ItemPedido item, Produto produto) => (item.Quantidade, item.Valor) switch
    {
        ({ } q, null) when q > 0 => q,
        (null, { } valor) when produto.Unidade == Unidades.Quilo => Medida.GramasPorValor(valor, produto.Preco),
        _ => null,
    };

    private Task<VendaConcluida?> JaConcluidaAsync(Guid chave) =>
        db.Vendas.Where(v => v.Chave == chave).Select(v => new VendaConcluida(v.Id, v.Total, true)).SingleOrDefaultAsync();

    public Task<List<VendaNaLista>> UltimasAsync(int quantas) =>
        db.Vendas.OrderByDescending(v => v.CriadaEm).ThenByDescending(v => v.Id).Take(quantas)
            .Select(v => new VendaNaLista(v.Id, v.CriadaEm, v.Pagamento, v.Total, v.EstornadaEm != null)).ToListAsync();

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
        return new(venda, pessoa, itens,
            await db.Clientes.Where(c => c.Id == venda.ClienteId).Select(c => c.Nome).SingleOrDefaultAsync(),
            await db.Entregas.AsNoTracking().SingleOrDefaultAsync(e => e.VendaId == id),
            await db.Contas.AsNoTracking().SingleOrDefaultAsync(c => c.VendaId == id),
            await RecebidoAsync(id));
    }

    /// <summary>Soma no caixa por meio, seja da venda na hora, do fiado quitado ou da entrega.</summary>
    private Task<Dictionary<string, decimal>> RecebidoAsync(long vendaId) =>
        db.MovimentosDeCaixa.Where(m => m.VendaId == vendaId).GroupBy(m => m.Meio)
            .Select(g => new { g.Key, Soma = g.Sum(m => m.Valor) }).Where(g => g.Soma != 0).ToDictionaryAsync(g => g.Key, g => g.Soma);

    /// <summary>Regra V8. Os itens voltam aos lotes de onde saíram, o que já foi recebido sai do caixa aberto agora, no mesmo
    /// meio, o fiado em aberto é cancelado e a entrega que não terminou também.</summary>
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

        // Quem recebe fiado ou entrega segura o caixa antes; com ele bloqueado aqui, nada mais entra por esta venda.
        var recebido = await RecebidoAsync(id);
        var devolver = recebido.GetValueOrDefault(Meios.Dinheiro);
        if (devolver > 0 && await caixas.EsperadoAsync(caixa) is var gaveta && gaveta < devolver)
            return Resultado.Falha($"Há só {gaveta:C} em dinheiro no caixa, e o estorno devolve {devolver:C}.");

        var agora = relogio.GetUtcNow();
        var entrega = await db.Entregas
            .FromSql($"SELECT * FROM entrega WHERE loja_id = {atual.Id} AND venda_id = {id} FOR UPDATE").SingleOrDefaultAsync();
        if (entrega is { Status: not PassosDaEntrega.Entregue }) entrega.Status = PassosDaEntrega.Cancelada;
        var conta = await db.Contas
            .FromSql($"SELECT * FROM conta WHERE loja_id = {atual.Id} AND venda_id = {id} FOR UPDATE").SingleOrDefaultAsync();
        if (conta is { QuitadaEm: null }) conta.CanceladaEm = agora;

        await estoque.DevolverAsync(await db.ItensDeVenda.Where(i => i.VendaId == id).ToListAsync());
        foreach (var (meio, valor) in recebido) caixas.Movimentar(caixa.Id, meio, -valor, $"Estorno da venda {id}", id, conta?.Id);
        venda.EstornadaEm = agora;
        venda.EstornoMotivo = justificativa;
        auditor.Registrar("Estornou venda", "venda", id,
            depois: new { venda.Total, venda.Pagamento, Devolvido = recebido, CaixaId = caixa.Id }, justificativa: justificativa);
        return Resultado.Sucesso;
    });
}
