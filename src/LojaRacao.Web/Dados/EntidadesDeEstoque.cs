namespace LojaRacao.Web.Dados;

/// <summary>Como o produto é contado. As quantidades são inteiras: unidades em "un", gramas em "kg".</summary>
public static class Unidades
{
    public const string Unidade = "un";
    public const string Quilo = "kg";
}

public static class TiposDeMovimento
{
    public const string Entrada = "entrada";
    public const string Venda = "venda";
    public const string Baixa = "baixa";
    public const string Abertura = "abertura";
    public const string Estorno = "estorno";
}

public class Produto : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public required string Nome { get; set; }
    public required string Categoria { get; set; }
    public required string Unidade { get; set; }
    /// <summary>Por unidade ou por quilo.</summary>
    public decimal Preco { get; set; }
    public int Minimo { get; set; }
    /// <summary>Peso da embalagem em gramas, só em produto "un".</summary>
    public int? PesoG { get; set; }
    /// <summary>Produto a granel que recebe o peso quando o saco é aberto.</summary>
    public long? GranelId { get; set; }
    public bool Ativo { get; set; } = true;
}

public class Lote : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public long ProdutoId { get; set; }
    public required string Codigo { get; set; }
    public DateOnly Validade { get; set; }
    /// <summary>Por unidade ou por quilo.</summary>
    public decimal Custo { get; set; }
    public int Saldo { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
}

public class MovimentoDeEstoque : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public long LoteId { get; set; }
    public required string Tipo { get; set; }
    /// <summary>Positivo entra, negativo sai.</summary>
    public int Quantidade { get; set; }
    /// <summary>Só em venda e estorno: diz para qual lote cada item volta.</summary>
    public long? VendaItemId { get; set; }
    public VendaItem? VendaItem { get; set; }
    public string? Motivo { get; set; }
    public long UsuarioId { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
}
