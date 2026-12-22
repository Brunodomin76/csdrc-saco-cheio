using LojaRacao.Web.Dados;

namespace LojaRacao.Web.Modulos.Clientes;

/// <summary>Contas da estimativa de recompra, em gramas inteiros.</summary>
public static class Racao
{
    /// <summary>Regra P3.</summary>
    public const int DiasParaAvisar = 3;

    /// <summary>Regra P1. Nulo quando falta ração, consumo ou última compra. Negativo: já deve ter acabado.</summary>
    public static int? DiasRestantes(Pet pet, DateOnly hoje) =>
        pet is { ProdutoId: not null, ConsumoGDia: { } consumo, UltimaCompra: { } compra, UltimaQtdG: { } gramas }
            ? gramas / consumo - (hoje.DayNumber - compra.DayNumber)
            : null;

    /// <summary>
    /// Regra P2. <paramref name="pets"/> são os do cliente que comem a ração vendida. Cada um fica com a parte da compra
    /// proporcional ao que come, e a soma das partes é exatamente a compra.
    /// </summary>
    public static void Comprar(IReadOnlyList<Pet> pets, long gramas, DateOnly hoje)
    {
        long consumoTotal = pets.Sum(p => (long)p.ConsumoGDia!.Value), consumoAteAqui = 0, repartido = 0;
        foreach (var pet in pets)
        {
            consumoAteAqui += pet.ConsumoGDia!.Value;
            var ate = gramas * consumoAteAqui / consumoTotal;
            pet.UltimaQtdG = (int)Math.Min(int.MaxValue, Sobra(pet, hoje) + ate - repartido);
            pet.UltimaCompra = hoje;
            repartido = ate;
        }
    }

    private static long Sobra(Pet pet, DateOnly hoje) => pet is { UltimaCompra: { } compra, UltimaQtdG: { } gramas }
        ? Math.Max(0, gramas - (long)pet.ConsumoGDia!.Value * (hoje.DayNumber - compra.DayNumber))
        : 0;
}
