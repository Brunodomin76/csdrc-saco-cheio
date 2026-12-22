using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace LojaRacao.Web.Infra;

/// <summary>
/// Lê números no formato brasileiro. O leitor padrão aceita "5.5" em pt-BR e entende 55; aqui, ponto só vale
/// como separador de milhar no lugar certo.
/// </summary>
public partial class LeitorDecimal : IModelBinder, IModelBinderProvider
{
    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    public static bool Ler(string? texto, out decimal valor)
    {
        valor = 0;
        texto = texto?.Trim();
        return texto is not null && Formato().IsMatch(texto)
            && decimal.TryParse(texto, NumberStyles.Number, Brasil, out valor);
    }

    public Task BindModelAsync(ModelBindingContext contexto)
    {
        var enviado = contexto.ValueProvider.GetValue(contexto.ModelName);
        if (enviado == ValueProviderResult.None) return Task.CompletedTask;

        contexto.ModelState.SetModelValue(contexto.ModelName, enviado);
        if (Ler(enviado.FirstValue, out var valor))
            contexto.Result = ModelBindingResult.Success(valor);
        else if (!string.IsNullOrWhiteSpace(enviado.FirstValue))
            contexto.ModelState.TryAddModelError(contexto.ModelName,
                $"{contexto.ModelMetadata.GetDisplayName()}: informe um número, com vírgula antes das casas decimais.");
        else if (contexto.ModelMetadata.IsReferenceOrNullableType)
            // Vazio é uma leitura válida. Sem dizer isso, o formulário seria recusado sem nenhuma mensagem.
            contexto.Result = ModelBindingResult.Success(null);
        else
            contexto.ModelState.TryAddModelError(contexto.ModelName, $"{contexto.ModelMetadata.GetDisplayName()}: preencha este campo.");
        return Task.CompletedTask;
    }

    public IModelBinder? GetBinder(ModelBinderProviderContext contexto) =>
        contexto.Metadata.UnderlyingOrModelType == typeof(decimal) ? this : null;

    [GeneratedRegex(@"^-?([0-9]+|[0-9]{1,3}(\.[0-9]{3})+)(,[0-9]+)?$")]
    private static partial Regex Formato();
}
