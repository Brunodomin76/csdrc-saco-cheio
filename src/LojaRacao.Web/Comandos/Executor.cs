using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Comandos;

/// <summary>Comandos de terminal: <c>dotnet run --project src/LojaRacao.Web -- nome-do-comando</c>.</summary>
public static class Executor
{
    public const string UsuarioFicticio = "gerencia.exemplo";

    public static async Task<int> ExecutarAsync(string comando, WebApplication app)
    {
        await using var escopo = app.Services.CreateAsyncScope();
        var resultado = comando switch
        {
            "criar-loja" => await CriarLojaAsync(escopo.ServiceProvider),
            "dados-ficticios" => await PedirECarregarAsync(escopo.ServiceProvider, app.Environment),
            _ => Resultado.Falha($"Comando desconhecido: {comando}. Use criar-loja ou dados-ficticios."),
        };
        if (resultado.Ok) return 0;
        Console.Error.WriteLine(resultado.Erro);
        return 1;
    }

    private static async Task<Resultado> CriarLojaAsync(IServiceProvider servicos)
    {
        var loja = Terminal.Perguntar("Nome da loja");
        var nome = Terminal.Perguntar("Nome da pessoa da Gerência");
        var usuario = Terminal.Perguntar("Usuário para entrar");
        if (Terminal.PedirSenha("Senha, com pelo menos 12 caracteres") is not { } senha)
            return Resultado.Falha("As senhas não são iguais. Nada foi criado.");

        var r = await servicos.GetRequiredService<ServicoDaLoja>().CriarAsync(loja, nome, usuario, senha);
        if (r.Ok) Console.WriteLine($"Loja criada. Entre com o usuário {usuario} e configure a segunda etapa.");
        return r;
    }

    private static async Task<Resultado> PedirECarregarAsync(IServiceProvider servicos, IHostEnvironment ambiente)
    {
        // Confere antes de perguntar, para não pedir senha à toa.
        if (!ambiente.IsDevelopment()) return SoEmDesenvolvimento;
        if (Terminal.PedirSenha("Senha para as pessoas fictícias, com pelo menos 12 caracteres") is not { } senha)
            return Resultado.Falha("As senhas não são iguais. Nada foi criado.");

        var r = await CarregarFicticiosAsync(servicos, ambiente, senha);
        if (r.Ok) Console.WriteLine("Pronto. Usuários: gerencia.exemplo, balcao.exemplo e entregador.exemplo.");
        return r;
    }

    private static readonly Resultado SoEmDesenvolvimento =
        Resultado.Falha("Os dados fictícios só podem ser carregados no ambiente Development.");

    public static async Task<Resultado> CarregarFicticiosAsync(IServiceProvider servicos, IHostEnvironment ambiente, string senha)
    {
        if (!ambiente.IsDevelopment()) return SoEmDesenvolvimento;

        var db = servicos.GetRequiredService<LojaContexto>();
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.UserName == UsuarioFicticio))
            return Resultado.Falha("Os dados fictícios já foram carregados neste banco.");

        var loja = await servicos.GetRequiredService<ServicoDaLoja>()
            .CriarAsync("Armazém do Bicho", "Gerência de Exemplo", UsuarioFicticio, senha);
        if (!loja.Ok) return loja;

        var acessos = servicos.GetRequiredService<ServicoDeAcessos>();
        var balcao = await acessos.CriarAsync("Balcão de Exemplo", "balcao.exemplo", Cargos.Balcao, senha);
        if (!balcao.Ok) return balcao;
        return await acessos.CriarAsync("Entregador de Exemplo", "entregador.exemplo", Cargos.Entregador, senha);
    }
}
