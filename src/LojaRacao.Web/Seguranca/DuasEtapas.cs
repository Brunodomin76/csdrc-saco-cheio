using Microsoft.AspNetCore.Authorization;

namespace LojaRacao.Web.Seguranca;

/// <summary>Página que a Gerência abre mesmo sem a segunda etapa configurada.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PermitidoSemDuasEtapasAttribute : Attribute;

/// <summary>Leva a Gerência sem segunda etapa para a tela de configuração, seja qual for a página ou o método.</summary>
public class ExigirDuasEtapas(RequestDelegate proximo)
{
    public const string Endereco = "/conta/duas-etapas";

    public Task InvokeAsync(HttpContext http)
    {
        var liberada = http.GetEndpoint()?.Metadata is { } dados
            && (dados.GetMetadata<PermitidoSemDuasEtapasAttribute>() is not null
                || dados.GetMetadata<IAllowAnonymous>() is not null);

        if (liberada || !http.User.IsInRole(Cargos.Gerencia) || http.User.HasClaim(c => c.Type == Declaracoes.DuasEtapas))
            return proximo(http);

        http.Response.Redirect(Endereco);
        return Task.CompletedTask;
    }
}
