using System.Text.Encodings.Web;
using System.Text.Json;
using LojaRacao.Web.Dados;

namespace LojaRacao.Web.Seguranca;

/// <summary>
/// Prepara o registro de auditoria. Quem chama grava com SaveChanges na mesma transação da operação.
/// Nunca passe senha, chave ou código aqui.
/// </summary>
public class Auditor(LojaContexto db, LojaAtual atual, TimeProvider relogio)
{
    private static readonly JsonSerializerOptions Formato = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public void Registrar(string acao, string entidade, long? entidadeId,
        object? antes = null, object? depois = null, string? justificativa = null) =>
        db.Auditoria.Add(new RegistroAuditoria
        {
            CriadoEm = relogio.GetUtcNow(),
            UsuarioId = atual.UsuarioId,
            Acao = acao,
            Entidade = entidade,
            EntidadeId = entidadeId,
            Antes = Json(antes),
            Depois = Json(depois),
            Justificativa = justificativa,
        });

    private static string? Json(object? dados) => dados is null ? null : JsonSerializer.Serialize(dados, Formato);
}
