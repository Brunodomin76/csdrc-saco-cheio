using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Clientes;

/// <param name="Limite">Nulo quando quem salva não pode mudar o limite: ele fica como está, ou zero no cadastro.</param>
public record DadosDoCliente(string Nome, string? Telefone, string? Endereco, decimal? Limite, bool Ativo);

/// <summary>Como a pessoa digita: consumo em gramas por dia e última compra em quilos.</summary>
public record DadosDoPet(string Nome, string Especie, long? ProdutoId, decimal? ConsumoG, decimal? UltimaQtdKg, DateOnly? UltimaCompra);

/// <param name="Dias">Regra P1. Nulo sem dados para estimar.</param>
public record PetNaLista(Pet Pet, string? Racao, int? Dias)
{
    public bool Avisar => Dias <= Clientes.Racao.DiasParaAvisar;

    public string? Duracao => Dias switch
    {
        null => null,
        < 0 => "deve ter acabado",
        0 => "acaba hoje",
        1 => "dura mais 1 dia",
        > 999 => "dura mais de 999 dias",
        _ => $"dura até {Pet.UltimaCompra!.Value.AddDays(Pet.UltimaQtdG!.Value / Pet.ConsumoGDia!.Value):dd/MM}, {Dias} dias",
    };
}

public record ClienteNaLista(Cliente Cliente, decimal Deve, IReadOnlyList<PetNaLista> Pets, bool JaComprou);

public record ClienteDetalhado(Cliente Cliente, IReadOnlyList<PetNaLista> Pets, IReadOnlyList<ContaFinanceira> Contas, bool JaComprou)
{
    public decimal Deve => Contas.Sum(c => c.Valor);
}

/// <summary>
/// A auditoria daqui não leva nome, telefone nem endereço: ela não pode ser apagada, e a pessoa pode pedir a exclusão
/// dos seus dados.
/// </summary>
public class ServicoDeClientes(LojaContexto db, LojaAtual atual, Auditor auditor, ServicoDaLoja loja)
{
    public static readonly string[] Especies = ["Cão", "Gato", "Pássaro", "Aves", "Outro"];
    private const int ConsumoMaximo = 1_000_000;

    /// <summary>Contas de fiado que ainda contam como dívida.</summary>
    private IQueryable<ContaFinanceira> EmAberto => db.Contas.Where(c =>
        c.Tipo == TiposDeConta.Receber && c.ClienteId != null && c.QuitadaEm == null && c.CanceladaEm == null);

    private IQueryable<Venda> Compras => db.Vendas.Where(v => v.ClienteId != null && v.EstornadaEm == null);

    /// <summary>Clientes ativos e desativados que ainda devem. Com <paramref name="todos"/>, inclui os demais.</summary>
    public async Task<List<ClienteNaLista>> ListarAsync(bool todos = false)
    {
        var hoje = await loja.HojeAsync();
        var dividas = await EmAberto.GroupBy(c => c.ClienteId!.Value)
            .Select(g => new { g.Key, Soma = g.Sum(c => c.Valor) }).ToDictionaryAsync(g => g.Key, g => g.Soma);
        var compraram = await Compras.Select(v => v.ClienteId!.Value).Distinct().ToHashSetAsync();
        var racoes = await RacoesAsync();
        var clientes = await db.Clientes.AsNoTracking().Include(c => c.Pets.OrderBy(p => p.Id))
            .OrderByDescending(c => c.Ativo).ThenBy(c => c.Nome).ThenBy(c => c.Id).ToListAsync();
        return [.. clientes.Where(c => todos || c.Ativo || dividas.ContainsKey(c.Id)).Select(c => new ClienteNaLista(
            c, dividas.GetValueOrDefault(c.Id), Estimar(c.Pets, racoes, hoje), compraram.Contains(c.Id)))];
    }

    /// <summary>Nulo quando não existe ou é de outra loja.</summary>
    public async Task<ClienteDetalhado?> ObterAsync(long id)
    {
        if (await db.Clientes.AsNoTracking().Include(c => c.Pets.OrderBy(p => p.Id)).SingleOrDefaultAsync(c => c.Id == id) is not { } cliente)
            return null;
        return new(cliente, Estimar(cliente.Pets, await RacoesAsync(), await loja.HojeAsync()),
            await EmAberto.AsNoTracking().Where(c => c.ClienteId == id).OrderBy(c => c.Vencimento).ThenBy(c => c.Id).ToListAsync(),
            await Compras.AnyAsync(v => v.ClienteId == id));
    }

    /// <summary>Produtos que servem de ração: a granel ou em embalagem com peso.</summary>
    public Task<List<Produto>> RacoesParaEscolherAsync(long? manter = null) => db.Produtos.AsNoTracking()
        .Where(p => (p.Ativo || p.Id == manter) && (p.Unidade == Unidades.Quilo || p.PesoG != null)).OrderBy(p => p.Nome).ToListAsync();

    /// <summary>Os itens da última venda ao cliente que não foi estornada, para repetir.</summary>
    public async Task<List<(long ProdutoId, int Quantidade)>> UltimaCompraAsync(long clienteId)
    {
        var venda = await Compras.Where(v => v.ClienteId == clienteId).OrderByDescending(v => v.Id).Select(v => (long?)v.Id).FirstOrDefaultAsync();
        if (venda is null) return [];
        var itens = await db.ItensDeVenda.Where(i => i.VendaId == venda).OrderBy(i => i.Id).Select(i => new { i.ProdutoId, i.Quantidade }).ToListAsync();
        return [.. itens.Select(i => (i.ProdutoId, i.Quantidade))];
    }

    /// <summary>Devolve o número do cliente criado.</summary>
    public async Task<(long? Id, string? Erro)> CriarAsync(DadosDoCliente dados)
    {
        var cliente = new Cliente { Nome = "" };
        var r = await db.EmTransacaoAsync(async () =>
        {
            cliente = new Cliente { Nome = "" };
            if (Preencher(cliente, dados) is { } erro) return Resultado.Falha(erro);
            db.Clientes.Add(cliente);
            await db.SaveChangesAsync();
            auditor.Registrar("Cadastrou cliente", "cliente", cliente.Id, depois: new { cliente.Limite, cliente.Ativo });
            return Resultado.Sucesso;
        });
        return r!.Ok ? (cliente.Id, null) : (null, r.Erro);
    }

    public Task<Resultado?> AlterarAsync(long id, DadosDoCliente dados) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(id) is not { } cliente) return null;
        var (antes, telefone, endereco) = (new { cliente.Limite, cliente.Ativo }, cliente.Telefone, cliente.Endereco);
        if (Preencher(cliente, dados) is { } erro) return Resultado.Falha(erro);
        auditor.Registrar("Alterou cliente", "cliente", id, antes, new
        {
            cliente.Limite, cliente.Ativo,
            MudouTelefone = cliente.Telefone != telefone, MudouEndereco = cliente.Endereco != endereco,
        });
        return Resultado.Sucesso;
    });

    /// <param name="petId">Nulo para cadastrar.</param>
    /// <returns>Nulo quando o cliente ou o pet não existe nesta loja.</returns>
    public Task<Resultado?> SalvarPetAsync(long clienteId, long? petId, DadosDoPet dados) => db.EmTransacaoAsync(async () =>
    {
        if (await BloquearAsync(clienteId) is null) return null;
        var pet = petId is null
            ? new Pet { ClienteId = clienteId, Nome = "", Especie = "" }
            : await db.Pets.SingleOrDefaultAsync(p => p.Id == petId && p.ClienteId == clienteId);
        if (pet is null) return null;

        var antes = petId is null ? null : Resumo(pet);
        if (await PreencherAsync(pet, dados) is { } erro) return Resultado.Falha(erro);
        if (petId is null) db.Pets.Add(pet);
        await db.SaveChangesAsync();
        auditor.Registrar(petId is null ? "Cadastrou pet" : "Alterou pet", "pet", pet.Id, antes, Resumo(pet));
        return Resultado.Sucesso;
    });

    // Para a venda, dentro da transação dela.

    /// <summary>Segura o fiado e os pets do cliente até o fim da operação.</summary>
    public Task<Cliente?> BloquearAsync(long id) =>
        db.Clientes.FromSql($"SELECT * FROM cliente WHERE loja_id = {atual.Id} AND id = {id} FOR UPDATE").SingleOrDefaultAsync();

    /// <summary>Dívida em aberto. Só vale como limite se o cliente já estiver bloqueado.</summary>
    public Task<decimal> DeveAsync(long clienteId) => EmAberto.Where(c => c.ClienteId == clienteId).SumAsync(c => c.Valor);

    /// <summary>Regra P2, com o cliente já bloqueado.</summary>
    /// <param name="comprado">Gramas por produto.</param>
    public async Task RegistrarCompraAsync(long clienteId, IReadOnlyDictionary<long, long> comprado, DateOnly hoje)
    {
        long[] ids = [.. comprado.Keys];
        var pets = await db.Pets.Where(p => p.ClienteId == clienteId && p.ConsumoGDia != null && p.ProdutoId != null && ids.Contains(p.ProdutoId.Value))
            .OrderBy(p => p.Id).ToListAsync();
        foreach (var grupo in pets.GroupBy(p => p.ProdutoId!.Value))
            Racao.Comprar([.. grupo], comprado[grupo.Key], hoje);
    }

    private static string? Preencher(Cliente cliente, DadosDoCliente dados)
    {
        if (string.IsNullOrWhiteSpace(dados.Nome)) return "Informe o nome.";
        if (dados.Limite is { } limite)
        {
            if (!Medida.EhDinheiro(limite)) return "Confira o limite de fiado, com até duas casas depois da vírgula.";
            cliente.Limite = limite;
        }
        cliente.Nome = dados.Nome.Trim();
        cliente.Telefone = Texto(dados.Telefone);
        cliente.Endereco = Texto(dados.Endereco);
        cliente.Ativo = dados.Ativo;
        return null;
    }

    private async Task<string?> PreencherAsync(Pet pet, DadosDoPet dados)
    {
        if (string.IsNullOrWhiteSpace(dados.Nome)) return "Informe o nome do pet.";
        if (!Especies.Contains(dados.Especie)) return "Escolha a espécie.";

        int? consumo = null, gramas = null;
        DateOnly? compra = null;
        if (dados.ProdutoId is { } produto)
        {
            if (produto != pet.ProdutoId && !(await RacoesParaEscolherAsync()).Exists(p => p.Id == produto))
                return "Escolha uma ração da lista.";
            if (dados.ConsumoG is not (>= 1 and <= ConsumoMaximo and var g) || g != decimal.Truncate(g))
                return "Informe o consumo por dia em gramas inteiros, maior que zero.";
            consumo = (int)g;
            if (dados.UltimaQtdKg is null != dados.UltimaCompra is null)
                return "Informe a quantidade e a data da última compra, ou deixe as duas vazias.";
            if (dados.UltimaQtdKg is { } kg)
            {
                gramas = Medida.Guardar(kg, Unidades.Quilo);
                if (gramas is null or 0) return "Confira a última compra em quilos, com até três casas depois da vírgula.";
                compra = dados.UltimaCompra;
                if (compra > await loja.HojeAsync()) return "A última compra não pode ser uma data futura.";
                if (compra < new DateOnly(2000, 1, 1)) return "Confira o ano da última compra.";
            }
        }
        (pet.Nome, pet.Especie, pet.ProdutoId, pet.ConsumoGDia, pet.UltimaQtdG, pet.UltimaCompra) =
            (dados.Nome.Trim(), dados.Especie, dados.ProdutoId, consumo, gramas, compra);
        return null;
    }

    private Task<Dictionary<long, string>> RacoesAsync() => (from p in db.Produtos
                                                            where db.Pets.Any(x => x.ProdutoId == p.Id)
                                                            select new { p.Id, p.Nome }).ToDictionaryAsync(p => p.Id, p => p.Nome);

    private static List<PetNaLista> Estimar(IEnumerable<Pet> pets, Dictionary<long, string> racoes, DateOnly hoje) =>
        [.. pets.Select(p => new PetNaLista(p, p.ProdutoId is { } r ? racoes[r] : null, Racao.DiasRestantes(p, hoje)))];

    private static string? Texto(string? digitado) => string.IsNullOrWhiteSpace(digitado) ? null : digitado.Trim();

    private static object Resumo(Pet p) => new { p.ProdutoId, p.ConsumoGDia, p.UltimaCompra, p.UltimaQtdG };
}
