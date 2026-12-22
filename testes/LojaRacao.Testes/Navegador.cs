using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LojaRacao.Testes;

/// <summary>Faz o que o navegador faria: guarda cookies e devolve o token do formulário.</summary>
public partial class Navegador(HttpClient cliente)
{
    public HttpClient Cliente => cliente;

    public Task<HttpResponseMessage> Get(string endereco) => cliente.GetAsync(endereco);

    public async Task<string> Html(string endereco)
    {
        var r = await cliente.GetAsync(endereco);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    /// <summary>Abre <paramref name="pagina"/> para pegar o token e envia o formulário para <paramref name="destino"/>.</summary>
    public async Task<HttpResponseMessage> Post(string pagina, string? destino = null, params (string Nome, string Valor)[] campos)
    {
        var token = Token().Match(await Html(pagina)).Groups[1].Value;
        Assert.NotEmpty(token);
        return await cliente.PostAsync(destino ?? pagina, new FormUrlEncodedContent(
            campos.Append(("__RequestVerificationToken", token)).Select(c => KeyValuePair.Create(c.Item1, c.Item2))));
    }

    /// <summary>Como o <c>fetch</c> da tela de venda, com o token no cabeçalho.</summary>
    public async Task<HttpResponseMessage> PostJson(string pagina, object corpo)
    {
        var envio = new HttpRequestMessage(HttpMethod.Post, pagina) { Content = JsonContent.Create(corpo) };
        envio.Headers.Add("RequestVerificationToken", Token().Match(await Html(pagina)).Groups[1].Value);
        return await cliente.SendAsync(envio);
    }

    /// <summary>O formulário voltou e diz o que corrigir.</summary>
    public static async Task RecusadoComMensagem(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Matches("<p class=\"bad\" role=\"alert\">[^<]+</p>", await r.Content.ReadAsStringAsync());
    }

    public Task<HttpResponseMessage> TentarEntrar(string usuario, string senha = Site.Senha, string pagina = "/entrar") =>
        Post(pagina, null, ("Usuario", usuario), ("Senha", senha));

    public async Task Entrar(string usuario) =>
        Assert.Equal(HttpStatusCode.Redirect, (await TentarEntrar(usuario)).StatusCode);

    /// <summary>Configura o aplicativo pela tela e devolve a chave e os códigos de recuperação.</summary>
    public async Task<(string Chave, string[] Codigos)> LigarDuasEtapas()
    {
        const string pagina = "/conta/duas-etapas";
        var chave = Chave().Match(await Html(pagina)).Groups[1].Value.Replace(" ", "");
        var r = await Post(pagina, pagina + "?handler=Ligar", ("codigo", CodigoAtual(chave)));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var codigos = Recuperacao().Matches(await Html(pagina)).Select(m => m.Groups[1].Value).ToArray();
        return (chave, codigos);
    }

    /// <summary>O que o aplicativo autenticador mostraria agora (RFC 6238).</summary>
    public static string CodigoAtual(string chave)
    {
        const string alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(chave.Select(c => Convert.ToString(alfabeto.IndexOf(c), 2).PadLeft(5, '0')));
        var segredo = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var passo = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(passo, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var resumo = HMACSHA1.HashData(segredo, passo);
        var numero = BinaryPrimitives.ReadInt32BigEndian(resumo.AsSpan(resumo[^1] & 0xf)) & 0x7fffffff;
        return (numero % 1_000_000).ToString("D6");
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Token();

    [GeneratedRegex("class=\"chave\">([^<]+)<")]
    private static partial Regex Chave();

    [GeneratedRegex("<li>([^<]+)</li>")]
    private static partial Regex Recuperacao();
}
