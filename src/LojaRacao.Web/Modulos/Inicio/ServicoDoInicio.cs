using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Clientes;
using LojaRacao.Web.Modulos.Entregas;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Modulos.Financeiro;

namespace LojaRacao.Web.Modulos.Inicio;

/// <param name="Grave">Já passou da hora: aparece em vermelho.</param>
public record Pendencia(string Titulo, string Detalhe, string Endereco, string Acao, bool Grave = false);

/// <summary>Junta o que as outras telas já calculam, para o Início nunca dizer um número diferente do delas.</summary>
public class ServicoDoInicio(
    ServicoDeEstoque estoque, ServicoDeEntregas entregas, ServicoDeClientes clientes, ServicoDeContas contas)
{
    public const int DiasParaVencerLote = 15;
    public const int DiasParaVencerConta = 3;
    private const int MaximoDeLotes = 5;
    private const int MaximoDeNomes = 6;

    /// <param name="comFinanceiro">Se quem vê pode ver as contas a pagar e o fiado atrasado da loja.</param>
    public async Task<List<Pendencia>> PendenciasAsync(bool comFinanceiro)
    {
        var lista = new List<Pendencia>();
        var produtos = await estoque.ListarAsync();
        var lotes = produtos.SelectMany(p => p.Lotes.Select(l => (p.Produto, Lote: l))).OrderBy(x => x.Lote.Validade).ThenBy(x => x.Lote.Id).ToList();

        Lotes(lista, [.. lotes.Where(x => x.Lote.Vencido)], (p, l) => new(
            $"Vencido: {p.Nome}", $"{Medida.Texto(l.Saldo, p.Unidade)} do lote {l.Codigo} fora da venda, à espera de baixa",
            $"/estoque/baixa/{l.Id}", "Dar baixa", Grave: true), n => $"Mais {n} {(n == 1 ? "lote vencido" : "lotes vencidos")}");
        Lotes(lista, [.. lotes.Where(x => x.Lote.DiasParaVencer is >= 0 and <= DiasParaVencerLote)], (p, l) => new(
            $"{Vence(l.DiasParaVencer)}: {p.Nome}", $"{Medida.Texto(l.Saldo, p.Unidade)} no lote {l.Codigo}",
            "/estoque", "Ver estoque"), n => $"Mais {n} {(n == 1 ? "lote vence" : "lotes vencem")} em até {DiasParaVencerLote} dias");

        var faltando = produtos.Where(p => p.AbaixoDoMinimo).Select(p => p.Produto.Nome).ToList();
        if (faltando.Count > 0)
            lista.Add(new($"{faltando.Count} {(faltando.Count == 1 ? "produto" : "produtos")} abaixo do mínimo", Nomes(faltando), "/estoque", "Ver estoque"));

        var abertas = (await entregas.ListarAsync()).Where(e => e.Entrega.Status != PassosDaEntrega.Entregue).Select(e => e.Cliente).ToList();
        if (abertas.Count > 0)
            lista.Add(new($"{abertas.Count} {(abertas.Count == 1 ? "entrega" : "entregas")} em aberto", Nomes(abertas), "/entregas", "Acompanhar"));

        var pets = (await clientes.ListarAsync()).Where(c => c.Cliente.Ativo)
            .SelectMany(c => c.Pets.Where(p => p.Avisar).Select(p => (p.Dias, Nome: $"{p.Pet.Nome} ({c.Cliente.Nome})")))
            .OrderBy(p => p.Dias).Select(p => p.Nome).ToList();
        if (pets.Count > 0)
            lista.Add(new($"Ração acabando para {pets.Count} {(pets.Count == 1 ? "pet" : "pets")}", Nomes(pets), "/clientes", "Avisar"));

        if (!comFinanceiro) return lista;

        var pagar = (await contas.ListarAsync(TiposDeConta.Pagar)).Where(c => c.Aberta && c.DiasParaVencer <= DiasParaVencerConta).ToList();
        var vencidas = pagar.Where(c => c.DiasParaVencer < 0).ToList();
        var proximas = pagar.Except(vencidas).ToList();
        if (vencidas.Count > 0) lista.Add(new($"{Soma(vencidas)} a pagar em atraso", Quem(vencidas), "/financeiro#pagar", "Ver contas", Grave: true));
        if (proximas.Count > 0)
            lista.Add(new($"{Soma(proximas)} a pagar em até {DiasParaVencerConta} dias", Quem(proximas), "/financeiro#pagar", "Ver contas"));
        var atrasado = (await contas.ListarAsync(TiposDeConta.Receber)).Where(c => c.Aberta && c.DiasParaVencer < 0).ToList();
        if (atrasado.Count > 0) lista.Add(new($"{Soma(atrasado)} de fiado atrasado", Quem(atrasado), "/financeiro#receber", "Ver fiado", Grave: true));
        return lista;
    }

    /// <summary>Uma linha por lote, até o limite, para uma lista longa não esconder as outras pendências.</summary>
    private static void Lotes(List<Pendencia> lista, List<(Produto Produto, LoteNaLista Lote)> lotes,
        Func<Produto, LoteNaLista, Pendencia> linha, Func<int, string> resto)
    {
        lista.AddRange(lotes.Take(MaximoDeLotes).Select(x => linha(x.Produto, x.Lote)));
        if (lotes.Count > MaximoDeLotes)
            lista.Add(new(resto(lotes.Count - MaximoDeLotes), Nomes(lotes.Skip(MaximoDeLotes).Select(x => x.Produto.Nome)), "/estoque", "Ver estoque"));
    }

    private static string Vence(int dias) => dias switch { 0 => "Vence hoje", 1 => "Vence amanhã", _ => $"Vence em {dias} dias" };

    private static string Soma(IEnumerable<ContaNaLista> contas) => contas.Sum(c => c.Conta.Valor).ToString("C");

    private static string Quem(IEnumerable<ContaNaLista> contas) => Nomes(contas.Select(c => c.Quem));

    private static string Nomes(IEnumerable<string> nomes)
    {
        List<string> unicos = [.. nomes.Distinct()];
        var texto = string.Join("; ", unicos.Take(MaximoDeNomes));
        return unicos.Count > MaximoDeNomes ? $"{texto} e mais {unicos.Count - MaximoDeNomes}" : texto;
    }
}
