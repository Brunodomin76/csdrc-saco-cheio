using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LojaRacao.Web.Dados;

public static class Transacoes
{
    private const int Tentativas = 3;

    /// <summary>
    /// Executa a operação inteira numa transação. Grava só se ela der certo e a repete quando o banco a cancela por
    /// travamento mútuo ou conflito. Por isso, a operação lê tudo de novo a cada vez e não guarda nada de fora.
    /// </summary>
    public static async Task<Resultado?> EmTransacaoAsync(this LojaContexto db, Func<Task<Resultado?>> operacao)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            // Sem isto, o EF devolveria os valores lidos antes do bloqueio.
            db.ChangeTracker.Clear();
            try
            {
                await using var transacao = await db.Database.BeginTransactionAsync();
                var resultado = await operacao();
                if (resultado is not { Ok: true }) return resultado;
                await db.SaveChangesAsync();
                await transacao.CommitAsync();
                return resultado;
            }
            catch (Exception e) when (tentativa < Tentativas && PodeRepetir(e))
            {
            }
        }
    }

    /// <summary>Se a gravação falhou por repetir um valor deste índice único.</summary>
    public static bool Repetiu(this DbUpdateException e, string indice) =>
        e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } erro && erro.ConstraintName == indice;

    // O EF embrulha o erro do banco de formas diferentes na leitura e na gravação.
    private static bool PodeRepetir(Exception? e) =>
        e is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure }
        || (e?.InnerException is { } causa && PodeRepetir(causa));
}
