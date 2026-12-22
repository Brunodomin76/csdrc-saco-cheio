namespace LojaRacao.Web.Modulos.Clientes;

/// <summary>Regra P3: monta o texto, e a pessoa copia e envia.</summary>
public static class Aviso
{
    /// <summary>Fala dos pets com ração acabando ou, se nenhum estiver, do que acaba antes. Nulo sem estimativa.</summary>
    public static string? Montar(string cliente, bool temEndereco, IEnumerable<PetNaLista> pets)
    {
        var estimados = pets.Where(p => p.Dias is not null).OrderBy(p => p.Dias).ToList();
        if (estimados.Count == 0) return null;
        var falar = estimados.Where((p, i) => i == 0 || p.Avisar).ToList();

        var situacoes = falar.Select((p, i) => $"a {(i == 0 ? "ração " : "")}de {p.Pet.Nome} {Situacao(p.Dias!.Value)}");
        var racoes = falar.Select(p => p.Racao!).Distinct();
        return $"Olá, {cliente}! Pelas nossas contas, {Juntar(situacoes)}. "
            + $"Quer que a gente separe {Juntar(racoes)}{(temEndereco ? " e entregue aí" : "")}?";
    }

    private static string Situacao(int dias) => dias switch
    {
        <= 0 => "está acabando",
        1 => "dura mais 1 dia",
        _ => $"dura mais {dias} dias",
    };

    private static string Juntar(IEnumerable<string> partes)
    {
        string[] todas = [.. partes];
        return todas.Length == 1 ? todas[0] : $"{string.Join(", ", todas[..^1])} e {todas[^1]}";
    }
}
