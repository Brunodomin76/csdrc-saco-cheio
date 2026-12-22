namespace LojaRacao.Web.Infra;

public static class CabecalhosDeSeguranca
{
    private const string Politica =
        "default-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static IApplicationBuilder UsarCabecalhosDeSeguranca(this IApplicationBuilder app) => app.Use((http, proximo) =>
    {
        // Na hora do envio, porque o tratamento de erro limpa os cabeçalhos já definidos.
        http.Response.OnStarting(() =>
        {
            http.Response.Headers.ContentSecurityPolicy = Politica;
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers["Referrer-Policy"] = "same-origin";
            return Task.CompletedTask;
        });
        return proximo(http);
    });
}
