using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using Microsoft.EntityFrameworkCore;

namespace LojaRacao.Web.Modulos.Historico;

/// <param name="Antes">Só os registros anteriores a este número, para seguir a lista sem repetir.</param>
public record FiltroDoHistorico(long? PessoaId, DateOnly? De, DateOnly? Ate, long? Antes);

public record RegistroNaLista(DateTimeOffset Quando, string Pessoa, string Acao, string? Detalhe, string? Justificativa, Atalho? Atalho);

/// <summary>Leitura da auditoria. Ela mostra custos e contas, então é só da Gerência.</summary>
public class ServicoDoHistorico(LojaContexto db, ServicoDaLoja loja)
{
    public const int PorPagina = 50;
    /// <summary>Longe o bastante do limite do calendário para somar um dia e converter o fuso.</summary>
    public static readonly DateOnly PrimeiroDia = new(2000, 1, 1), UltimoDia = new(2999, 12, 31);

    /// <summary>Do mais novo para o mais antigo.</summary>
    /// <returns>Os registros e, quando há mais, o número para pedir a página seguinte.</returns>
    public async Task<(List<RegistroNaLista> Registros, long? Proximo)> ListarAsync(FiltroDoHistorico filtro)
    {
        var consulta = db.Auditoria.AsNoTracking();
        if (filtro.PessoaId is { } pessoa) consulta = consulta.Where(a => a.UsuarioId == pessoa);
        if (filtro.Antes is { } antes) consulta = consulta.Where(a => a.Id < antes);
        if (filtro.De is { } de)
        {
            var (desde, _) = await loja.PeriodoAsync(de, de);
            consulta = consulta.Where(a => a.CriadoEm >= desde);
        }
        if (filtro.Ate is { } ultimo)
        {
            var (_, ate) = await loja.PeriodoAsync(ultimo, ultimo);
            consulta = consulta.Where(a => a.CriadoEm < ate);
        }

        var achados = await consulta.OrderByDescending(a => a.Id).Take(PorPagina + 1).ToListAsync();
        var pagina = achados.Take(PorPagina).ToList();
        var pessoas = await PessoasAsync();
        long?[] pets = [.. pagina.Where(a => a.Entidade == "pet").Select(a => a.EntidadeId)];
        var donos = await db.Pets.Where(p => pets.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.ClienteId);
        return ([.. pagina.Select(a => new RegistroNaLista(a.CriadoEm,
                a.UsuarioId is { } id ? pessoas.GetValueOrDefault(id, "Pessoa removida") : "Instalação do sistema",
                a.Acao, Relato.Detalhar(a), a.Justificativa, Relato.AtalhoDe(a, donos)))],
            achados.Count > PorPagina ? pagina[^1].Id : null);
    }

    /// <summary>Todas, também as desativadas, por nome.</summary>
    public Task<Dictionary<long, string>> PessoasAsync() => db.Users.ToDictionaryAsync(u => u.Id, u => u.Nome);
}
