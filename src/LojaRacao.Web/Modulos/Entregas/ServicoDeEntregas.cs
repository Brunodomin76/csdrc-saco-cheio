using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Caixa;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Vendas;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Entregas;

public record ItemDaEntrega(string Produto, string Unidade, int Quantidade);

/// <param name="Recebido">Rótulo do meio, quando o pagamento na entrega já entrou no caixa.</param>
public record EntregaNaLista(
    Entrega Entrega, string Cliente, string? Telefone, string Pagamento, decimal Total, string? Recebido, IReadOnlyList<ItemDaEntrega> Itens)
{
    /// <summary>Regra N2: o que quem entrega ainda precisa cobrar.</summary>
    public bool Cobrar => Pagamento == Pagamentos.NaEntrega && Total > 0 && Recebido is null;
}

/// <summary>Regras N1 e N2. O Entregador usa: nada aqui leva custo nem dívida.</summary>
public class ServicoDeEntregas(
    LojaContexto db, LojaAtual atual, Auditor auditor, TimeProvider relogio, ServicoDaLoja loja, ServicoDeCaixa caixas)
{
    private const string NaoExisteMais = "Esta entrega foi cancelada pelo estorno da venda.";

    /// <summary>As que faltam, da mais antiga para a mais nova, e as entregues hoje.</summary>
    public async Task<List<EntregaNaLista>> ListarAsync()
    {
        var fuso = await loja.FusoAsync();
        var meiaNoite = (await loja.HojeAsync()).ToDateTime(TimeOnly.MinValue);
        var desde = new DateTimeOffset(meiaNoite, fuso.GetUtcOffset(meiaNoite)).ToUniversalTime();

        var entregas = await (from e in db.Entregas.AsNoTracking()
                              join v in db.Vendas on e.VendaId equals v.Id
                              join c in db.Clientes on v.ClienteId equals c.Id
                              where e.Status == PassosDaEntrega.Separar || e.Status == PassosDaEntrega.EmRota
                                  || (e.Status == PassosDaEntrega.Entregue && e.EntregueEm >= desde)
                              orderby e.Id
                              select new { Entrega = e, c.Nome, c.Telefone, v.Pagamento, v.Total }).ToListAsync();
        long[] vendas = [.. entregas.Select(e => e.Entrega.VendaId)];
        var itens = (await (from i in db.ItensDeVenda
                            join p in db.Produtos on i.ProdutoId equals p.Id
                            where vendas.Contains(i.VendaId)
                            orderby i.Id
                            select new { i.VendaId, p.Nome, p.Unidade, i.Quantidade }).ToListAsync())
            .ToLookup(i => i.VendaId, i => new ItemDaEntrega(i.Nome, i.Unidade, i.Quantidade));
        var recebidos = (await db.MovimentosDeCaixa.Where(m => m.VendaId != null && vendas.Contains(m.VendaId.Value) && m.Valor > 0)
            .Select(m => new { m.VendaId, m.Meio }).ToListAsync()).ToLookup(m => m.VendaId!.Value, m => m.Meio);
        return [.. entregas.Select(e => new EntregaNaLista(e.Entrega, e.Nome, e.Telefone, e.Pagamento, e.Total,
            e.Pagamento == Pagamentos.NaEntrega && recebidos[e.Entrega.VendaId].FirstOrDefault() is { } meio ? Meios.Rotulos[meio] : null,
            [.. itens[e.Entrega.VendaId]]))];
    }

    /// <summary>Nulo quando não existe ou é de outra loja, aqui e em <see cref="ConcluirAsync"/>.</summary>
    public Task<Resultado?> SairAsync(long id) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(id) is not { } entrega) return null;
        if (entrega.Status == PassosDaEntrega.Cancelada) return Resultado.Falha(NaoExisteMais);
        if (entrega.Status != PassosDaEntrega.Separar) return Resultado.Falha("Esta entrega já saiu.");
        entrega.Status = PassosDaEntrega.EmRota;
        entrega.SaiuEm = relogio.GetUtcNow();
        auditor.Registrar("Saiu para entrega", "entrega", id, depois: new { entrega.VendaId });
        return Resultado.Sucesso;
    });

    /// <param name="meio">Como o cliente pagou. Obrigatório só quando havia algo a cobrar na entrega.</param>
    public Task<Resultado?> ConcluirAsync(long id, string? meio) => db.EmTransacaoAsync(async () =>
    {
        // Pagamento e total da venda não mudam, então dá para ler antes e só bloquear o caixa se ele for usado.
        var venda = await (from e in db.Entregas
                           join v in db.Vendas on e.VendaId equals v.Id
                           where e.Id == id
                           select new { v.Id, v.Pagamento, v.Total }).SingleOrDefaultAsync();
        if (venda is null) return null;
        var cobrar = venda.Pagamento == Pagamentos.NaEntrega && venda.Total > 0;
        var caixa = cobrar ? await caixas.BloquearAbertoParaVendaAsync() : null;

        var entrega = (await BloquearAsync(id))!;
        if (entrega.Status == PassosDaEntrega.Cancelada) return Resultado.Falha(NaoExisteMais);
        if (entrega.Status == PassosDaEntrega.Entregue) return Resultado.Falha("Esta entrega já foi concluída.");
        if (entrega.Status != PassosDaEntrega.EmRota) return Resultado.Falha("Marque primeiro que a entrega saiu.");
        if (cobrar)
        {
            if (meio is null || !Meios.Rotulos.ContainsKey(meio)) return Resultado.Falha("Escolha como o cliente pagou.");
            if (caixa is null) return Resultado.Falha("O caixa está fechado. Peça ao Balcão para abrir e tente de novo.");
            caixas.Movimentar(caixa.Id, meio, venda.Total, $"Entrega da venda {venda.Id}", venda.Id);
        }
        entrega.Status = PassosDaEntrega.Entregue;
        entrega.EntregueEm = relogio.GetUtcNow();
        auditor.Registrar("Concluiu entrega", "entrega", id,
            depois: new { entrega.VendaId, Recebido = cobrar ? venda.Total : 0, Meio = cobrar ? meio : null });
        return Resultado.Sucesso;
    });

    private Task<Entrega?> BloquearAsync(long id) =>
        db.Entregas.FromSql($"SELECT * FROM entrega WHERE loja_id = {atual.Id} AND id = {id} FOR UPDATE").SingleOrDefaultAsync();
}
