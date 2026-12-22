namespace LojaRacao.Web.Dados;

public class Cliente : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public required string Nome { get; set; }
    public string? Telefone { get; set; }
    public string? Endereco { get; set; }
    /// <summary>Limite de fiado. Zero: não compra fiado.</summary>
    public decimal Limite { get; set; }
    public bool Ativo { get; set; } = true;
    public List<Pet> Pets { get; } = [];
}

/// <summary>Sem ração ou sem última compra, o pet fica no cadastro, mas fora da estimativa.</summary>
public class Pet : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public long ClienteId { get; set; }
    public required string Nome { get; set; }
    public required string Especie { get; set; }
    public long? ProdutoId { get; set; }
    public int? ConsumoGDia { get; set; }
    public DateOnly? UltimaCompra { get; set; }
    /// <summary>O que havia em casa no dia da última compra, já com a sobra.</summary>
    public int? UltimaQtdG { get; set; }
}

/// <summary>Os passos da regra N1, nesta ordem, mais a entrega de venda estornada.</summary>
public static class PassosDaEntrega
{
    public const string Separar = "separar";
    public const string EmRota = "em_rota";
    public const string Entregue = "entregue";
    public const string Cancelada = "cancelada";

    public static readonly IReadOnlyDictionary<string, string> Rotulos = new Dictionary<string, string>
    {
        [Separar] = "Separar",
        [EmRota] = "Em rota",
        [Entregue] = "Entregue",
        [Cancelada] = "Cancelada",
    };
}

public class Entrega : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public long VendaId { get; set; }
    /// <summary>Cópia do cadastro no momento da venda (regra N3).</summary>
    public required string Endereco { get; set; }
    public string Status { get; set; } = PassosDaEntrega.Separar;
    public DateTimeOffset? SaiuEm { get; set; }
    public DateTimeOffset? EntregueEm { get; set; }
}

public static class TiposDeConta
{
    public const string Pagar = "pagar";
    public const string Receber = "receber";
}

/// <summary>Conta a pagar ou a receber. O fiado é uma conta a receber com cliente.</summary>
public class ContaFinanceira : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public required string Tipo { get; set; }
    public long? ClienteId { get; set; }
    public string? Fornecedor { get; set; }
    public long? VendaId { get; set; }
    public required string Descricao { get; set; }
    public decimal Valor { get; set; }
    public DateOnly Vencimento { get; set; }
    public DateTimeOffset? QuitadaEm { get; set; }
    public DateTimeOffset? CanceladaEm { get; set; }
}
