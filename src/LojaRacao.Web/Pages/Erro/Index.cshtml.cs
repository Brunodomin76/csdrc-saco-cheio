using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LojaRacao.Web.Pages.Erro;

// O erro pode vir de um POST reencaminhado para cá, com token inválido. Esta página não altera nada.
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class IndexModel(ILogger<IndexModel> log) : PageModel
{
    public int Situacao { get; private set; }
    public string? Codigo { get; private set; }
    public string Voltar { get; private set; } = "/entrar";

    public void OnGet(int situacao) => Preparar(situacao);

    public void OnPost(int situacao) => Preparar(situacao);

    private void Preparar(int situacao)
    {
        Situacao = situacao;
        if (Telas.Do(User).FirstOrDefault() is { } primeira) Voltar = primeira.Endereco;
        if (HttpContext.Features.Get<IExceptionHandlerPathFeature>() is { } falha)
        {
            Codigo = HttpContext.TraceIdentifier;
            log.LogError("Erro com o código {Codigo} em {Caminho}", Codigo, falha.Path);
        }
    }
}
