using LojaRacao.Web.Dados;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LojaRacao.Web.Seguranca;

// Com propriedades, e não construtor, para o EF traduzir filtros e ordenação sobre a consulta.
public record Pessoa
{
    public required long Id { get; init; }
    public required string Nome { get; init; }
    public required string Usuario { get; init; }
    public required string Cargo { get; init; }
    public required bool Ativo { get; init; }
    public required bool DuasEtapas { get; init; }
}

/// <summary>Cadastro de pessoas e proteção das contas. Cada operação é uma transação, com a auditoria dentro.</summary>
public class ServicoDeAcessos(LojaContexto db, UserManager<Usuario> pessoas, LojaAtual atual, Auditor auditor)
{
    private const string Entidade = "usuario";

    public Task<List<Pessoa>> ListarAsync() => Consulta().OrderByDescending(p => p.Ativo).ThenBy(p => p.Nome).ToListAsync();

    /// <summary>Nulo quando não existe ou é de outra loja.</summary>
    public Task<Pessoa?> ObterAsync(long id) => Consulta().SingleOrDefaultAsync(p => p.Id == id);

    private IQueryable<Pessoa> Consulta() =>
        from u in db.Users
        join uc in db.UserRoles on u.Id equals uc.UserId
        join c in db.Roles on uc.RoleId equals c.Id
        select new Pessoa
        {
            Id = u.Id, Nome = u.Nome, Usuario = u.UserName!, Cargo = c.Name!, Ativo = u.Ativo, DuasEtapas = u.TwoFactorEnabled,
        };

    public async Task<Resultado> CriarAsync(string nome, string usuario, string cargo, string senha)
    {
        try
        {
            return await EmTransacaoAsync(() => CriarNaTransacaoAsync(nome, usuario, cargo, senha));
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Dois cadastros com o mesmo usuário no mesmo instante: a conferência passa nos dois e o banco recusa um.
            return Resultado.Falha("Esse nome de usuário já existe. Escolha outro.");
        }
    }

    /// <summary>Para quem já abriu a transação, como a criação da loja.</summary>
    public async Task<Resultado> CriarNaTransacaoAsync(string nome, string usuario, string cargo, string senha)
    {
        if (string.IsNullOrWhiteSpace(nome)) return Resultado.Falha("Informe o nome.");
        if (!Cargos.Rotulos.ContainsKey(cargo)) return Resultado.Falha("Escolha o cargo.");

        var novo = new Usuario { Nome = nome.Trim(), UserName = usuario.Trim() };
        var criado = await pessoas.CreateAsync(novo, senha);
        if (!criado.Succeeded) return Resultado.De(criado);
        var comCargo = await pessoas.AddToRoleAsync(novo, cargo);
        if (!comCargo.Succeeded) return Resultado.De(comCargo);

        auditor.Registrar("Cadastrou pessoa", Entidade, novo.Id,
            depois: new { novo.Nome, Usuario = novo.UserName, Cargo = cargo, novo.Ativo });
        return Resultado.Sucesso;
    }

    public Task<Resultado?> AlterarAsync(long id, string nome, string cargo, bool ativo) => ComPessoaAsync(id, async pessoa =>
    {
        if (string.IsNullOrWhiteSpace(nome)) return Resultado.Falha("Informe o nome.");
        if (!Cargos.Rotulos.ContainsKey(cargo)) return Resultado.Falha("Escolha o cargo.");

        var cargoAntes = (await pessoas.GetRolesAsync(pessoa)).Single();
        var antes = new { pessoa.Nome, Cargo = cargoAntes, pessoa.Ativo };
        var mudouAcesso = cargo != cargoAntes || ativo != pessoa.Ativo;

        if (mudouAcesso && pessoa.Id == atual.UsuarioId)
            return Resultado.Falha("Peça a outra pessoa da Gerência para mudar o seu cargo ou desativar você.");
        if (cargoAntes == Cargos.Gerencia && pessoa.Ativo && (cargo != Cargos.Gerencia || !ativo)
            && !await Consulta().AnyAsync(p => p.Id != id && p.Ativo && p.Cargo == Cargos.Gerencia))
            return Resultado.Falha("A loja precisa de pelo menos uma pessoa ativa na Gerência.");

        pessoa.Nome = nome.Trim();
        pessoa.Ativo = ativo;
        if (cargo != cargoAntes)
        {
            var tirou = await pessoas.RemoveFromRoleAsync(pessoa, cargoAntes);
            if (!tirou.Succeeded) return Resultado.De(tirou);
            var deu = await pessoas.AddToRoleAsync(pessoa, cargo);
            if (!deu.Succeeded) return Resultado.De(deu);
        }
        // Trocar o carimbo encerra as sessões abertas da pessoa na próxima conferência do cookie.
        var salvo = mudouAcesso ? await pessoas.UpdateSecurityStampAsync(pessoa) : await pessoas.UpdateAsync(pessoa);
        if (!salvo.Succeeded) return Resultado.De(salvo);

        auditor.Registrar("Alterou pessoa", Entidade, id, antes, new { pessoa.Nome, Cargo = cargo, pessoa.Ativo });
        return Resultado.Sucesso;
    });

    /// <summary>A Gerência define uma senha nova para outra pessoa e tira o bloqueio por tentativas.</summary>
    public Task<Resultado?> RedefinirSenhaAsync(long id, string senha) => ComPessoaAsync(id, async pessoa =>
    {
        if (id == atual.UsuarioId) return Resultado.Falha("Para trocar a sua senha, use Minha senha.");

        var r = await pessoas.ResetPasswordAsync(pessoa, await pessoas.GeneratePasswordResetTokenAsync(pessoa), senha);
        if (!r.Succeeded) return Resultado.De(r);
        await pessoas.SetLockoutEndDateAsync(pessoa, null);
        await pessoas.ResetAccessFailedCountAsync(pessoa);
        auditor.Registrar("Redefiniu a senha de outra pessoa", Entidade, id);
        return Resultado.Sucesso;
    });

    /// <summary>Para quem perdeu o celular e os códigos. A pessoa configura de novo no próximo login.</summary>
    public Task<Resultado?> RedefinirDuasEtapasAsync(long id) => ComPessoaAsync(id, async pessoa =>
    {
        if (id == atual.UsuarioId) return Resultado.Falha("Para trocar o seu aplicativo, use Segunda etapa.");

        await DesligarDuasEtapasAsync(pessoa);
        auditor.Registrar("Redefiniu a segunda etapa de outra pessoa", Entidade, id);
        return Resultado.Sucesso;
    });

    public Task<Resultado> TrocarMinhaSenhaAsync(Usuario eu, string senhaAtual, string nova) => EmTransacaoAsync(async () =>
    {
        var r = await pessoas.ChangePasswordAsync(eu, senhaAtual, nova);
        if (r.Succeeded) auditor.Registrar("Trocou a própria senha", Entidade, eu.Id);
        return Resultado.De(r);
    });

    /// <summary>Liga a segunda etapa se o código confere. Devolve os códigos de recuperação, mostrados uma só vez.</summary>
    public async Task<(Resultado Resultado, string[] Codigos)> LigarDuasEtapasAsync(Usuario eu, string codigo)
    {
        string[] codigos = [];
        var resultado = await EmTransacaoAsync(async () =>
        {
            var provedor = pessoas.Options.Tokens.AuthenticatorTokenProvider;
            if (!await pessoas.VerifyTwoFactorTokenAsync(eu, provedor, SoCodigo(codigo)))
                return Resultado.Falha("O código não confere. Veja se a hora do celular está certa e digite o código atual.");

            var r = await pessoas.SetTwoFactorEnabledAsync(eu, true);
            if (!r.Succeeded) return Resultado.De(r);
            codigos = await NovosCodigosAsync(eu);
            auditor.Registrar("Configurou a segunda etapa", Entidade, eu.Id);
            return Resultado.Sucesso;
        });
        return (resultado, resultado.Ok ? codigos : []);
    }

    public async Task<string[]> GerarCodigosAsync(Usuario eu)
    {
        string[] codigos = [];
        await EmTransacaoAsync(async () =>
        {
            codigos = await NovosCodigosAsync(eu);
            auditor.Registrar("Gerou novos códigos de recuperação", Entidade, eu.Id);
            return Resultado.Sucesso;
        });
        return codigos;
    }

    public Task TrocarMeuAplicativoAsync(Usuario eu) => EmTransacaoAsync(async () =>
    {
        await DesligarDuasEtapasAsync(eu);
        auditor.Registrar("Trocou o aplicativo da segunda etapa", Entidade, eu.Id);
        return Resultado.Sucesso;
    });

    /// <summary>Os aplicativos mostram o código com espaço no meio.</summary>
    public static string SoCodigo(string codigo) => codigo.Replace(" ", "").Replace("-", "");

    private async Task<string[]> NovosCodigosAsync(Usuario pessoa) =>
        [.. await pessoas.GenerateNewTwoFactorRecoveryCodesAsync(pessoa, 10) ?? []];

    private async Task DesligarDuasEtapasAsync(Usuario pessoa)
    {
        Exigir(await pessoas.SetTwoFactorEnabledAsync(pessoa, false));
        Exigir(await pessoas.ResetAuthenticatorKeyAsync(pessoa));
        // Sem isto, os códigos antigos voltariam a valer quando a segunda etapa fosse religada.
        await pessoas.GenerateNewTwoFactorRecoveryCodesAsync(pessoa, 0);
    }

    private static void Exigir(IdentityResult r)
    {
        if (!r.Succeeded) throw new InvalidOperationException("O Identity recusou a operação: " + r);
    }

    private async Task<Resultado?> ComPessoaAsync(long id, Func<Usuario, Task<Resultado>> operacao)
    {
        var existe = false;
        var resultado = await EmTransacaoAsync(async () =>
        {
            // Uma mudança de acesso por vez em cada loja: duas pessoas da Gerência não se desativam ao mesmo tempo.
            await db.Lojas.FromSql($"SELECT * FROM loja WHERE id = {atual.Id} FOR UPDATE").SingleAsync();
            var pessoa = await db.Users.SingleOrDefaultAsync(u => u.Id == id);
            if (pessoa is null) return Resultado.Falha("Pessoa não encontrada.");
            existe = true;
            return await operacao(pessoa);
        });
        return existe ? resultado : null;
    }

    private async Task<Resultado> EmTransacaoAsync(Func<Task<Resultado>> operacao)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var resultado = await operacao();
        if (!resultado.Ok) return resultado;
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return resultado;
    }
}
