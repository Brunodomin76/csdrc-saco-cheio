using System.Security.Claims;

namespace LojaRacao.Web.Seguranca;

/// <summary>Loja e pessoa da operação. No site vêm do login; nos comandos de terminal, de <see cref="Definir"/>.</summary>
public class LojaAtual(IHttpContextAccessor http)
{
    private long? definida;

    public long? Id => definida ?? Ler(Declaracoes.Loja);
    public long? UsuarioId => Ler(ClaimTypes.NameIdentifier);

    public void Definir(long lojaId) => definida = lojaId;

    private long? Ler(string tipo) =>
        long.TryParse(http.HttpContext?.User.FindFirstValue(tipo), out var valor) ? valor : null;
}

/// <summary>Dados extras gravados no cookie de login.</summary>
public static class Declaracoes
{
    public const string Loja = "loja_id";
    public const string Nome = "nome";
    public const string DuasEtapas = "duas_etapas";
}
