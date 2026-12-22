using System.Security.Claims;
using LojaRacao.Web.Dados;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LojaRacao.Web.Seguranca;

/// <summary>
/// O login e a conferência do cookie acontecem antes de existir loja atual, por isso estas duas buscas ignoram
/// o filtro. Páginas nunca usam FindById com número vindo da URL: usam <see cref="ServicoDeAcessos"/>, que filtra.
/// </summary>
public class ArmazemDeUsuarios(LojaContexto db, IdentityErrorDescriber erros)
    : UserStore<Usuario, IdentityRole<long>, LojaContexto, long>(db, erros)
{
    public override Task<Usuario?> FindByIdAsync(string userId, CancellationToken cancelar = default)
    {
        var id = ConvertIdFromString(userId);
        return Context.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.Id == id, cancelar);
    }

    public override Task<Usuario?> FindByNameAsync(string normalizedUserName, CancellationToken cancelar = default) =>
        Context.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancelar);
}

/// <summary>Impede o login de quem foi desativado.</summary>
public class GerenteDeLogin(
    UserManager<Usuario> pessoas, IHttpContextAccessor http, IUserClaimsPrincipalFactory<Usuario> fabrica,
    IOptions<IdentityOptions> opcoes, ILogger<SignInManager<Usuario>> log, IAuthenticationSchemeProvider esquemas,
    IUserConfirmation<Usuario> confirmacao)
    : SignInManager<Usuario>(pessoas, http, fabrica, opcoes, log, esquemas, confirmacao)
{
    public override async Task<bool> CanSignInAsync(Usuario user) => user.Ativo && await base.CanSignInAsync(user);
}

public class FabricaDeDeclaracoes(
    UserManager<Usuario> pessoas, RoleManager<IdentityRole<long>> cargos, IOptions<IdentityOptions> opcoes)
    : UserClaimsPrincipalFactory<Usuario, IdentityRole<long>>(pessoas, cargos, opcoes)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Usuario user)
    {
        var identidade = await base.GenerateClaimsAsync(user);
        identidade.AddClaim(new(Declaracoes.Loja, user.LojaId.ToString()));
        identidade.AddClaim(new(Declaracoes.Nome, user.Nome));
        // Ligar a segunda etapa troca o carimbo de segurança e derruba as outras sessões. Por isso, uma sessão
        // com esta marca passou pelo código no login ou acabou de configurar o aplicativo.
        if (user.TwoFactorEnabled) identidade.AddClaim(new(Declaracoes.DuasEtapas, "sim"));
        return identidade;
    }
}

public class ErrosEmPortugues : IdentityErrorDescriber
{
    private static IdentityError Erro(string codigo, string texto) => new() { Code = codigo, Description = texto };

    public override IdentityError DefaultError() =>
        Erro(nameof(DefaultError), "Não deu para salvar. Tente de novo.");
    public override IdentityError ConcurrencyFailure() =>
        Erro(nameof(ConcurrencyFailure), "Outra pessoa mudou este cadastro. Abra de novo e repita a mudança.");
    public override IdentityError DuplicateUserName(string userName) =>
        Erro(nameof(DuplicateUserName), "Esse nome de usuário já existe. Escolha outro.");
    public override IdentityError InvalidUserName(string? userName) =>
        Erro(nameof(InvalidUserName), "No usuário, use só letras sem acento, números, ponto, hífen, sublinhado, arroba ou mais.");
    public override IdentityError PasswordTooShort(int length) =>
        Erro(nameof(PasswordTooShort), $"A senha precisa ter pelo menos {length} caracteres.");
    public override IdentityError PasswordMismatch() =>
        Erro(nameof(PasswordMismatch), "A senha atual não confere.");
    public override IdentityError InvalidToken() =>
        Erro(nameof(InvalidToken), "O pedido expirou. Tente de novo.");
}
