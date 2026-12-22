using Microsoft.AspNetCore.Authorization;

namespace LojaRacao.Web.Seguranca;

public static class Cargos
{
    public const string Gerencia = "Gerencia";
    public const string Balcao = "Balcao";
    public const string Entregador = "Entregador";

    public static readonly IReadOnlyDictionary<string, string> Rotulos = new Dictionary<string, string>
    {
        [Gerencia] = "Gerência",
        [Balcao] = "Balcão",
        [Entregador] = "Entregador",
    };
}

/// <summary>Permissões da seção 6 da especificação.</summary>
public static class Politicas
{
    public const string PodeVerInicio = nameof(PodeVerInicio);
    /// <summary>Vender, abrir, retirar e fechar o caixa.</summary>
    public const string PodeVender = nameof(PodeVender);
    public const string PodePassarDoDescontoLimite = nameof(PodePassarDoDescontoLimite);
    public const string PodeEstornar = nameof(PodeEstornar);
    /// <summary>Entrada, baixa e abertura de saco.</summary>
    public const string PodeMovimentarEstoque = nameof(PodeMovimentarEstoque);
    public const string PodeEditarProdutos = nameof(PodeEditarProdutos);
    public const string PodeVerCustos = nameof(PodeVerCustos);
    public const string PodeCuidarDeClientes = nameof(PodeCuidarDeClientes);
    public const string PodeMudarLimiteDeFiado = nameof(PodeMudarLimiteDeFiado);
    public const string PodeReceberFiado = nameof(PodeReceberFiado);
    public const string PodeCuidarDeEntregas = nameof(PodeCuidarDeEntregas);
    public const string PodeVerFinanceiro = nameof(PodeVerFinanceiro);
    public const string PodeVerHistorico = nameof(PodeVerHistorico);
    public const string PodeGerenciarUsuarios = nameof(PodeGerenciarUsuarios);
    public const string PodeConfigurarLoja = nameof(PodeConfigurarLoja);

    private static readonly string[] SoGerencia = [Cargos.Gerencia];
    private static readonly string[] Atendimento = [Cargos.Gerencia, Cargos.Balcao];
    private static readonly string[] Todos = [Cargos.Gerencia, Cargos.Balcao, Cargos.Entregador];

    public static readonly IReadOnlyDictionary<string, string[]> CargosPorPolitica = new Dictionary<string, string[]>
    {
        [PodeVerInicio] = Atendimento,
        [PodeVender] = Atendimento,
        [PodePassarDoDescontoLimite] = SoGerencia,
        [PodeEstornar] = SoGerencia,
        [PodeMovimentarEstoque] = Atendimento,
        [PodeEditarProdutos] = SoGerencia,
        [PodeVerCustos] = SoGerencia,
        [PodeCuidarDeClientes] = Atendimento,
        [PodeMudarLimiteDeFiado] = SoGerencia,
        // A loja ainda vai dizer se o Balcão recebe fiado (seção 12). Até lá, só a Gerência.
        [PodeReceberFiado] = SoGerencia,
        [PodeCuidarDeEntregas] = Todos,
        [PodeVerFinanceiro] = SoGerencia,
        [PodeVerHistorico] = SoGerencia,
        [PodeGerenciarUsuarios] = SoGerencia,
        [PodeConfigurarLoja] = SoGerencia,
    };

    public static void Registrar(AuthorizationOptions opcoes)
    {
        opcoes.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        foreach (var (politica, cargos) in CargosPorPolitica)
            opcoes.AddPolicy(politica, p => p.RequireAuthenticatedUser().RequireRole(cargos));
    }
}
