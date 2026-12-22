using LojaRacao.Web.Dados;

namespace LojaRacao.Web.Modulos.Estoque;

/// <summary>Converte entre o que a pessoa digita e lê (unidades ou quilos) e o inteiro guardado (unidades ou gramas).</summary>
public static class Medida
{
    private const int Maximo = 100_000;

    /// <summary>Nulo quando não é inteiro em "un", passa de três casas em "kg" ou está fora da faixa.</summary>
    public static int? Guardar(decimal digitado, string unidade)
    {
        if (digitado is < 0 or > Maximo) return null;
        var valor = unidade == Unidades.Quilo ? digitado * 1000 : digitado;
        return valor == decimal.Truncate(valor) ? (int)valor : null;
    }

    public static decimal Mostrar(long guardado, string unidade) =>
        unidade == Unidades.Quilo ? guardado / 1000m : guardado;

    /// <param name="guardado">Aceita também somas de um período, que podem passar do inteiro.</param>
    public static string Texto(long guardado, string unidade) =>
        $"{Mostrar(guardado, unidade):#,##0.###} {(unidade == Unidades.Quilo ? "kg" : "un.")}";

    /// <summary>Preço ou custo de uma quantidade, arredondado ao centavo.</summary>
    public static decimal Valor(int guardado, string unidade, decimal porMedida) =>
        Centavos(Mostrar(guardado, unidade) * porMedida);

    /// <summary>Quantos gramas o valor compra, no grama mais próximo. Nulo quando não dá nem um grama.</summary>
    public static int? GramasPorValor(decimal valor, decimal precoPorQuilo)
    {
        if (valor <= 0 || !EhDinheiro(valor)) return null;
        var gramas = Math.Round(valor * 1000m / precoPorQuilo, 0, MidpointRounding.AwayFromZero);
        return gramas is >= 1 and <= Maximo * 1000m ? (int)gramas : null;
    }

    public static decimal Centavos(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    public static bool EhDinheiro(decimal valor) => valor is >= 0 and <= 9_999_999m && Centavos(valor) == valor;
}
