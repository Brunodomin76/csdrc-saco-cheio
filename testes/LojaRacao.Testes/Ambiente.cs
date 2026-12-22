using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace LojaRacao.Testes;

/// <summary>O site rodando em memória sobre o PostgreSQL real, no banco loja_teste.</summary>
public class Site : WebApplicationFactory<Program>
{
    public const string Senha = "senha-so-de-teste";

    private static readonly Lazy<string> Conexao = new(PrepararBanco);
    private static int sequencia;

    public Relogio Relogio { get; } = new();
    protected virtual int TentativasPorMinuto => 10_000;

    protected override void ConfigureWebHost(IWebHostBuilder host)
    {
        host.UseEnvironment("Testes");
        host.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Loja"] = Conexao.Value,
            ["Acesso:TentativasPorMinuto"] = TentativasPorMinuto.ToString(),
        }));
        host.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(Relogio)));
    }

    /// <summary>Apaga e recria as tabelas uma vez por execução. Recusa qualquer banco que não seja o loja_teste.</summary>
    private static string PrepararBanco()
    {
        var conexao = new ConfigurationBuilder().AddUserSecrets("loja-racao-web").AddEnvironmentVariables().Build()
            .GetConnectionString("LojaTeste")
            ?? throw new InvalidOperationException("Defina ConnectionStrings:LojaTeste para rodar os testes. Veja o README.");
        if (new NpgsqlConnectionStringBuilder(conexao).Database != "loja_teste")
            throw new InvalidOperationException("Os testes apagam o banco e só rodam no loja_teste.");

        using var db = new LojaContexto(
            new DbContextOptionsBuilder<LojaContexto>().UseNpgsql(conexao).Options, new LojaAtual(new Microsoft.AspNetCore.Http.HttpContextAccessor()));
        db.Database.ExecuteSqlRaw("DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        db.Database.Migrate();
        return conexao;
    }

    public static string Unico(string prefixo) => $"{prefixo}{Interlocked.Increment(ref sequencia)}";

    /// <summary>Executa com os serviços do site, como se fosse alguém da loja informada.</summary>
    public async Task<T> NaLoja<T>(long? lojaId, Func<IServiceProvider, Task<T>> acao, long? pessoaId = null)
    {
        await using var escopo = Services.CreateAsyncScope();
        if (lojaId is { } id) escopo.ServiceProvider.GetRequiredService<LojaAtual>().Definir(id, pessoaId);
        return await acao(escopo.ServiceProvider);
    }

    public Task<T> NoBanco<T>(long lojaId, Func<LojaContexto, Task<T>> acao) =>
        NaLoja(lojaId, s => acao(s.GetRequiredService<LojaContexto>()));

    /// <summary>Loja nova, com uma pessoa na Gerência ainda sem segunda etapa.</summary>
    public Task<Conta> CriarLoja() => NaLoja(null, async s =>
    {
        var usuario = Unico("gerencia");
        var r = await s.GetRequiredService<ServicoDaLoja>().CriarAsync(Unico("Loja "), "Pessoa da Gerência", usuario, Senha);
        Assert.Null(r.Erro);
        var pessoa = await s.GetRequiredService<LojaContexto>().Users.SingleAsync();
        return new Conta(pessoa.LojaId, pessoa.Id, usuario);
    });

    public Task<Conta> CriarPessoa(long lojaId, string cargo) => NaLoja(lojaId, async s =>
    {
        var usuario = Unico(cargo.ToLowerInvariant());
        var r = await s.GetRequiredService<ServicoDeAcessos>().CriarAsync("Pessoa " + usuario, usuario, cargo, Senha);
        Assert.Null(r.Erro);
        var pessoa = await s.GetRequiredService<LojaContexto>().Users.SingleAsync(u => u.UserName == usuario);
        return new Conta(lojaId, pessoa.Id, usuario);
    });

    public Navegador Abrir() => new(CreateClient(new()
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("https://localhost"),
    }));

    /// <summary>Navegador já logado, com a segunda etapa configurada quando o cargo exige.</summary>
    public async Task<(Navegador Navegador, Conta Conta)> Entrar(string cargo, long? lojaId = null)
    {
        var loja = lojaId ?? (await CriarLoja()).LojaId;
        var conta = await CriarPessoa(loja, cargo);
        var navegador = Abrir();
        await navegador.Entrar(conta.Usuario);
        if (cargo == Cargos.Gerencia) await navegador.LigarDuasEtapas();
        return (navegador, conta);
    }
}

public record Conta(long LojaId, long Id, string Usuario);

/// <summary>Relógio que os testes adiantam.</summary>
public class Relogio : TimeProvider
{
    private TimeSpan adiantado;

    public void Adiantar(TimeSpan tempo) => adiantado += tempo;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + adiantado;
}
