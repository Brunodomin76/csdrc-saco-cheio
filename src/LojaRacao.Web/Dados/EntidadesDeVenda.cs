namespace LojaRacao.Web.Dados;

/// <summary>Meios em que o dinheiro entra no caixa. Fiado e "na entrega" chegam na etapa 4.</summary>
public static class Meios
{
    public const string Dinheiro = "dinheiro";
    public const string Pix = "pix";
    public const string Cartao = "cartao";

    public static readonly IReadOnlyDictionary<string, string> Rotulos = new Dictionary<string, string>
    {
        [Dinheiro] = "Dinheiro",
        [Pix] = "Pix",
        [Cartao] = "Cartão",
    };
}

/// <summary>Do troco inicial ao fechamento. Só um fica aberto por loja.</summary>
public class CaixaDaLoja : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public DateTimeOffset AbertoEm { get; set; }
    public long AbertoPor { get; set; }
    public decimal Inicial { get; set; }
    public DateTimeOffset? FechadoEm { get; set; }
    public long? FechadoPor { get; set; }
    public decimal? Esperado { get; set; }
    public decimal? Contado { get; set; }
}

public class Venda : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    /// <summary>Criada pela tela. Repetir o envio devolve a mesma venda.</summary>
    public Guid Chave { get; set; }
    public DateTimeOffset CriadaEm { get; set; }
    public long UsuarioId { get; set; }
    public long CaixaId { get; set; }
    public decimal Desconto { get; set; }
    public decimal Total { get; set; }
    public required string Pagamento { get; set; }
    public DateTimeOffset? EstornadaEm { get; set; }
    public string? EstornoMotivo { get; set; }
    public List<VendaItem> Itens { get; } = [];
}

public class VendaItem : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public long VendaId { get; set; }
    public long ProdutoId { get; set; }
    public int Quantidade { get; set; }
    /// <summary>Cópia do cadastro no momento da venda.</summary>
    public decimal Preco { get; set; }
    /// <summary>Soma dos lotes realmente consumidos.</summary>
    public decimal CustoTotal { get; set; }
    public decimal Total { get; set; }
}

public class MovimentoDeCaixa : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public long CaixaId { get; set; }
    public required string Meio { get; set; }
    /// <summary>Negativo em retirada e estorno.</summary>
    public decimal Valor { get; set; }
    public required string Descricao { get; set; }
    public long? VendaId { get; set; }
    public long UsuarioId { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
}
