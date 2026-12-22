using Microsoft.AspNetCore.Identity;

namespace LojaRacao.Web.Dados;

/// <summary>Registro que pertence a uma loja. O contexto filtra e preenche <see cref="LojaId"/>.</summary>
public interface IDaLoja
{
    long LojaId { get; set; }
}

public class Loja
{
    public const string FusoPadrao = "America/Sao_Paulo";
    public const decimal DescontoPadrao = 5m;
    public const int PrazoFiadoPadrao = 30;

    public long Id { get; set; }
    public required string Nome { get; set; }
    public string Fuso { get; set; } = FusoPadrao;
    public decimal DescontoMaxPct { get; set; } = DescontoPadrao;
    public int PrazoFiadoDias { get; set; } = PrazoFiadoPadrao;
}

public class Usuario : IdentityUser<long>, IDaLoja
{
    public long LojaId { get; set; }
    public required string Nome { get; set; }
    public bool Ativo { get; set; } = true;
}

public class RegistroAuditoria : IDaLoja
{
    public long Id { get; set; }
    public long LojaId { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public long? UsuarioId { get; set; }
    public required string Acao { get; set; }
    public required string Entidade { get; set; }
    public long? EntidadeId { get; set; }
    public string? Antes { get; set; }
    public string? Depois { get; set; }
    public string? Justificativa { get; set; }
}
