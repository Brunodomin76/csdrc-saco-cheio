using System.Security.Claims;

namespace LojaRacao.Web.Seguranca;

public record Tela(string Endereco, string Titulo, string Politica);

/// <summary>Itens do menu, na ordem em que aparecem.</summary>
public static class Telas
{
    public static readonly IReadOnlyList<Tela> Todas =
    [
        new("/", "Início", Politicas.PodeVerInicio),
        new("/vender", "Vender", Politicas.PodeVender),
        new("/estoque", "Estoque", Politicas.PodeMovimentarEstoque),
        new("/clientes", "Clientes", Politicas.PodeCuidarDeClientes),
        new("/entregas", "Entregas", Politicas.PodeCuidarDeEntregas),
        new("/caixa", "Caixa", Politicas.PodeVender),
        new("/financeiro", "Financeiro", Politicas.PodeVerFinanceiro),
        new("/historico", "Histórico", Politicas.PodeVerHistorico),
        new("/usuarios", "Usuários", Politicas.PodeGerenciarUsuarios),
        new("/configuracoes", "Configurações", Politicas.PodeConfigurarLoja),
    ];

    public static IEnumerable<Tela> Do(ClaimsPrincipal pessoa) =>
        Todas.Where(t => Politicas.CargosPorPolitica[t.Politica].Any(pessoa.IsInRole));

    /// <summary>Para onde ir depois do login: o endereço pedido ou a primeira tela do cargo.</summary>
    public static string Destino(IEnumerable<string> cargos, string? pedido, bool pedidoEhLocal) =>
        pedidoEhLocal && pedido is not (null or "" or "/")
            ? pedido
            : Todas.FirstOrDefault(t => Politicas.CargosPorPolitica[t.Politica].Intersect(cargos).Any())?.Endereco ?? "/";
}
