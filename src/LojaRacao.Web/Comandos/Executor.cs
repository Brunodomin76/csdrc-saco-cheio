using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;

namespace LojaRacao.Web.Comandos;

/// <summary>Comandos de terminal: <c>dotnet run --project src/LojaRacao.Web -- nome-do-comando</c>.</summary>
public static class Executor
{
    public static async Task<int> ExecutarAsync(string comando, WebApplication app)
    {
        await using var escopo = app.Services.CreateAsyncScope();
        var resultado = comando switch
        {
            "criar-loja" => await CriarLojaAsync(escopo.ServiceProvider),
            "dados-ficticios" => await CarregarFicticiosAsync(escopo.ServiceProvider, app.Environment),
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

    private static async Task<Resultado> CarregarFicticiosAsync(IServiceProvider servicos, IHostEnvironment ambiente)
    {
        var r = await DadosFicticios.CarregarAsync(servicos, ambiente,
            () => Terminal.PedirSenha("Senha para as pessoas fictícias, com pelo menos 12 caracteres"));
        if (r.Ok) Console.WriteLine("Pronto. Usuários: gerencia.exemplo, balcao.exemplo e entregador.exemplo.");
        return r;
    }
}
