using LojaRacao.Web.Dados;
using LojaRacao.Web.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Configuracoes;

public class ServicoDaLoja(LojaContexto db, LojaAtual atual, Auditor auditor, ServicoDeAcessos acessos, TimeProvider relogio)
{
    public static readonly IReadOnlyDictionary<string, string> Fusos = new Dictionary<string, string>
    {
        ["America/Noronha"] = "Fernando de Noronha",
        ["America/Sao_Paulo"] = "Brasília",
        ["America/Manaus"] = "Manaus, Cuiabá e Campo Grande",
        ["America/Rio_Branco"] = "Rio Branco",
    };

    public Task<Loja> ObterAsync() => db.Lojas.AsNoTracking().SingleAsync();

    /// <summary>O dia de hoje no fuso da loja.</summary>
    public async Task<DateOnly> HojeAsync() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), await FusoAsync()).DateTime);

    /// <summary>Para mostrar as horas gravadas em UTC.</summary>
    public async Task<TimeZoneInfo> FusoAsync() =>
        TimeZoneInfo.FindSystemTimeZoneById(await db.Lojas.Select(l => l.Fuso).SingleAsync());

    /// <summary>Do começo do primeiro dia até antes do começo do dia seguinte ao último, no fuso da loja.</summary>
    public async Task<(DateTimeOffset Desde, DateTimeOffset Ate)> PeriodoAsync(DateOnly primeiro, DateOnly ultimo)
    {
        var fuso = await FusoAsync();
        DateTimeOffset MeiaNoite(DateOnly dia)
        {
            var local = dia.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(local, fuso.GetUtcOffset(local)).ToUniversalTime();
        }
        return (MeiaNoite(primeiro), MeiaNoite(ultimo.AddDays(1)));
    }

    /// <summary>Cria a loja e a primeira pessoa da Gerência. Usado só pelos comandos de terminal.</summary>
    public async Task<Resultado> CriarAsync(string nome, string nomePessoa, string usuario, string senha)
    {
        if (string.IsNullOrWhiteSpace(nome)) return Resultado.Falha("Informe o nome da loja.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        var loja = new Loja { Nome = nome.Trim() };
        db.Lojas.Add(loja);
        await db.SaveChangesAsync();
        atual.Definir(loja.Id);

        auditor.Registrar("Criou a loja", "loja", loja.Id, depois: Resumo(loja));
        var pessoa = await acessos.CriarNaTransacaoAsync(nomePessoa, usuario, Cargos.Gerencia, senha);
        if (!pessoa.Ok) return pessoa;
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return Resultado.Sucesso;
    }

    public async Task<Resultado> ConfigurarAsync(string nome, string fuso, decimal descontoMaxPct, int prazoFiadoDias)
    {
        if (string.IsNullOrWhiteSpace(nome)) return Resultado.Falha("Informe o nome da loja.");
        if (!Fusos.ContainsKey(fuso)) return Resultado.Falha("Escolha o fuso horário.");
        if (descontoMaxPct is < 0 or > 100 || decimal.Round(descontoMaxPct, 2) != descontoMaxPct)
            return Resultado.Falha("Informe o desconto de 0 a 100, com até duas casas depois da vírgula.");
        if (prazoFiadoDias is < 1 or > 365) return Resultado.Falha("Informe o prazo do fiado de 1 a 365 dias.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        var loja = await db.Lojas.FromSql($"SELECT * FROM loja WHERE id = {atual.Id} FOR UPDATE").SingleAsync();
        var antes = Resumo(loja);
        (loja.Nome, loja.Fuso, loja.DescontoMaxPct, loja.PrazoFiadoDias) = (nome.Trim(), fuso, descontoMaxPct, prazoFiadoDias);
        auditor.Registrar("Alterou as configurações da loja", "loja", loja.Id, antes, Resumo(loja));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return Resultado.Sucesso;
    }

    private static object Resumo(Loja l) => new { l.Nome, l.Fuso, l.DescontoMaxPct, l.PrazoFiadoDias };
}
