using Microsoft.AspNetCore.Identity;

namespace LojaRacao.Web.Seguranca;

/// <summary>Resposta de um serviço: sucesso, ou o texto que a pessoa precisa ler.</summary>
public record Resultado(string? Erro)
{
    public static readonly Resultado Sucesso = new((string?)null);

    public bool Ok => Erro is null;

    public static Resultado Falha(string erro) => new(erro);

    public static Resultado De(IdentityResult r) =>
        r.Succeeded ? Sucesso : new(string.Join(" ", r.Errors.Select(e => e.Description)));
}
