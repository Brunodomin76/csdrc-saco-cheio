using System.Globalization;
using System.Text.Json;
using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Modulos.Estoque;
using LojaRacao.Web.Seguranca;

namespace LojaRacao.Web.Modulos.Historico;

public record Atalho(string Texto, string Endereco);

/// <summary>Transforma o registro da auditoria em frase. O que ele não conhece aparece com o nome do campo, e não some.</summary>
public static class Relato
{
    private delegate string? Formato(JsonElement valor, JsonElement registro);

    private static readonly Formato Texto = (v, _) => v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText();
    private static readonly Formato Dinheiro = (v, _) => v.GetDecimal().ToString("C");
    private static readonly Formato Data = (v, _) =>
        DateOnly.ParseExact(v.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy");
    private static readonly Formato Gramas = (v, _) => Medida.Texto(v.GetInt32(), Unidades.Quilo);
    private static readonly Formato NaUnidade = (v, r) =>
        Medida.Texto(v.GetInt32(), r.TryGetProperty("unidade", out var u) ? u.GetString()! : Unidades.Unidade);
    private static readonly Formato SimOuNao = (v, _) => v.GetBoolean() ? "sim" : "não";
    /// <summary>Só vale a pena dizer quando aconteceu.</summary>
    private static readonly Formato SeSim = (v, _) => v.GetBoolean() ? "sim" : null;
    private static readonly Formato Oculto = (_, _) => null;

    private static Formato Rotulo(IReadOnlyDictionary<string, string> rotulos) => (v, _) => rotulos.GetValueOrDefault(v.GetString()!, v.GetString()!);

    /// <summary>Na ordem em que aparecem na frase, porque o banco não guarda a ordem dos campos.</summary>
    private static readonly (string Campo, string Nome, Formato Formato)[] Campos =
    [
        ("produto", "Produto", Texto), ("lote", "Lote", Texto), ("nome", "Nome", Texto), ("usuario", "Usuário", Texto),
        ("cargo", "Cargo", Rotulo(Cargos.Rotulos)), ("fornecedor", "Para", Texto), ("descricao", "Descrição", Texto),
        ("quantidade", "Quantidade", NaUnidade), ("validade", "Validade", Data), ("custo", "Custo", Dinheiro), ("perda", "Perda", Dinheiro),
        ("granel", "Passou para", Texto), ("gramas", "Peso", Gramas), ("custo_por_quilo", "Custo por quilo", Dinheiro),
        ("categoria", "Categoria", Texto), ("preco", "Preço", Dinheiro), ("minimo", "Mínimo", NaUnidade), ("peso_g", "Peso da embalagem", Gramas),
        ("total", "Total", Dinheiro), ("desconto", "Desconto", (v, r) => v.GetDecimal() == 0 ? null : Dinheiro(v, r)),
        ("pagamento", "Pagamento", Rotulo(Pagamentos.Rotulos)), ("itens", "Itens", Texto), ("entregar", "Com entrega", SeSim),
        ("valor", "Valor", Dinheiro), ("recebido", "Recebido", (v, r) => v.GetDecimal() == 0 ? null : Dinheiro(v, r)),
        ("meio", "Meio", Rotulo(Meios.Rotulos)), ("devolvido", "Devolvido", PorMeio), ("vencimento", "Vencimento", Data),
        ("inicial", "Troco inicial", Dinheiro), ("esperado", "Esperado", Dinheiro), ("contado", "Contado", Dinheiro), ("diferenca", "Diferença", Dinheiro),
        ("limite", "Limite de fiado", Dinheiro), ("mudou_telefone", "Mudou o telefone", SeSim), ("mudou_endereco", "Mudou o endereço", SeSim),
        ("consumo_g_dia", "Consumo por dia", (v, _) => $"{v.GetInt32():#,##0} g"), ("ultima_compra", "Última compra", Data),
        ("ultima_qtd_g", "Quantidade em casa", Gramas),
        ("fuso", "Fuso", Rotulo(ServicoDaLoja.Fusos)), ("desconto_max_pct", "Desconto máximo", (v, _) => $"{v.GetDecimal():0.##}%"),
        ("prazo_fiado_dias", "Prazo do fiado", (v, _) => $"{v.GetInt32()} dias"), ("ativo", "Ativo", SimOuNao),
        ("produto_id", "Ração", (v, _) => "produto " + v.GetInt64()), ("granel_id", "Abre no granel", (v, _) => "produto " + v.GetInt64()),
        // Já ditos de outro jeito: na quantidade, no atalho ou só úteis para suporte.
        ("unidade", "", Oculto), ("venda_id", "", Oculto), ("cliente_id", "", Oculto), ("caixa_id", "", Oculto), ("lote_granel_id", "", Oculto),
    ];

    /// <summary>Numa alteração, só o que mudou. Nulo quando não há o que contar.</summary>
    public static string? Detalhar(RegistroAuditoria registro)
    {
        if (registro.Depois is null) return null;
        using var depois = JsonDocument.Parse(registro.Depois);
        using var antes = registro.Antes is null ? null : JsonDocument.Parse(registro.Antes);

        var partes = new List<string>();
        var desconhecidos = depois.RootElement.EnumerateObject().Select(p => p.Name).Except(Campos.Select(c => c.Campo))
            .Select(nome => (Campo: nome, Nome: nome.Replace('_', ' '), Formato: Texto));
        foreach (var (campo, nome, formato) in Campos.Concat(desconhecidos))
        {
            if (!depois.RootElement.TryGetProperty(campo, out var novo)) continue;
            var agora = Mostrar(novo, depois.RootElement, formato);
            if (antes is not null && antes.RootElement.TryGetProperty(campo, out var velho))
            {
                var era = Mostrar(velho, antes.RootElement, formato);
                if (era != agora) partes.Add($"{nome}: de {era ?? "vazio"} para {agora ?? "vazio"}");
            }
            // Todo cadastro começa ativo: não é novidade.
            else if (agora is not null && !(antes is null && campo == "ativo" && novo.ValueKind == JsonValueKind.True)) partes.Add($"{nome}: {agora}");
        }
        return partes.Count > 0 ? string.Join("; ", partes) : antes is null ? null : "Salvou sem mudar nada";
    }

    /// <param name="donos">Cliente de cada pet da página.</param>
    public static Atalho? AtalhoDe(RegistroAuditoria r, IReadOnlyDictionary<long, long> donos) => (r.Entidade, r.EntidadeId) switch
    {
        ("venda", { } id) => new($"Venda {id}", $"/vendas/{id}"),
        ("cliente", { } id) => new("Ver cliente", $"/clientes/{id}"),
        ("pet", { } id) when donos.TryGetValue(id, out var cliente) => new("Ver pet", $"/clientes/{cliente}/pets/{id}"),
        ("produto", { } id) => new("Ver produto", $"/estoque/produtos/{id}"),
        ("usuario", { } id) => new("Ver pessoa", $"/usuarios/{id}"),
        ("entrega", _) when Numero(r, "venda_id") is { } venda => new($"Venda {venda}", $"/vendas/{venda}"),
        ("conta", _) when Numero(r, "cliente_id") is { } cliente => new("Ver cliente", $"/clientes/{cliente}"),
        _ => null,
    };

    private static long? Numero(RegistroAuditoria r, string campo)
    {
        if (r.Depois is null) return null;
        using var depois = JsonDocument.Parse(r.Depois);
        return depois.RootElement.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
    }

    private static string? Mostrar(JsonElement valor, JsonElement registro, Formato formato) =>
        valor.ValueKind == JsonValueKind.Null ? null : formato(valor, registro);

    private static string? PorMeio(JsonElement valor, JsonElement _)
    {
        var partes = valor.EnumerateObject().Select(m => $"{m.Value.GetDecimal():C} em {Meios.Rotulos.GetValueOrDefault(m.Name, m.Name)}").ToList();
        return partes.Count == 0 ? null : string.Join(" e ", partes);
    }
}
