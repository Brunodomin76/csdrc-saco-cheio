using LojaRacao.Web.Dados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LojaRacao.Web.Infra;

/// <summary>Responde se o banco atende. A página /saude é aberta: só diz sim ou não, sem o motivo.</summary>
public class Saude(LojaContexto db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext contexto, CancellationToken cancelar = default)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1", cancelar);
        return HealthCheckResult.Healthy();
    }
}
