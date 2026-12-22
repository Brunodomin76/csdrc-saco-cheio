using LojaRacao.Web.Dados;
using LojaRacao.Web.Modulos.Configuracoes;
using LojaRacao.Web.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Net.Codecrete.QrCodeGenerator;

namespace LojaRacao.Web.Pages.Conta;

[Authorize]
[PermitidoSemDuasEtapas]
public class DuasEtapasModel(
    ServicoDeAcessos acessos, ServicoDaLoja lojas, UserManager<Usuario> pessoas, SignInManager<Usuario> login) : PageModel
{
    private const int Margem = 4;

    /// <summary>Passa pelo cookie cifrado do TempData e some depois de mostrada.</summary>
    [TempData]
    public string[]? CodigosNovos { get; set; }

    public bool Ligada { get; private set; }
    public int CodigosRestantes { get; private set; }
    public string Continuar { get; private set; } = "/";
    public string Chave { get; private set; } = "";
    public string EnderecoDoAplicativo { get; private set; } = "";
    public string QrDesenho { get; private set; } = "";
    public int QrTamanho { get; private set; }

    public async Task<IActionResult> OnGetAsync() =>
        await pessoas.GetUserAsync(User) is { } eu ? await MostrarAsync(eu) : Challenge();

    public async Task<IActionResult> OnPostLigarAsync(string? codigo)
    {
        if (await pessoas.GetUserAsync(User) is not { } eu) return Challenge();
        if (eu.TwoFactorEnabled) return RedirectToPage();

        var (r, codigos) = await acessos.LigarDuasEtapasAsync(eu, codigo ?? "");
        if (!r.Ok) return await RecusarAsync(eu, r.Erro!);
        return await ConcluirAsync(eu, codigos);
    }

    public async Task<IActionResult> OnPostCodigosAsync(string? senha)
    {
        if (await pessoas.GetUserAsync(User) is not { } eu) return Challenge();
        if (!eu.TwoFactorEnabled) return RedirectToPage();
        if (!await SenhaConfereAsync(eu, senha)) return await RecusarAsync(eu, "A senha não confere.");
        return await ConcluirAsync(eu, await acessos.GerarCodigosAsync(eu));
    }

    public async Task<IActionResult> OnPostTrocarAsync(string? senha)
    {
        if (await pessoas.GetUserAsync(User) is not { } eu) return Challenge();
        if (!eu.TwoFactorEnabled) return RedirectToPage();
        if (!await SenhaConfereAsync(eu, senha)) return await RecusarAsync(eu, "A senha não confere.");
        await acessos.TrocarMeuAplicativoAsync(eu);
        return await ConcluirAsync(eu, null);
    }

    // Conta os erros no bloqueio, para uma sessão esquecida aberta não servir para adivinhar a senha.
    private async Task<bool> SenhaConfereAsync(Usuario eu, string? senha) =>
        (await login.CheckPasswordSignInAsync(eu, senha ?? "", lockoutOnFailure: true)).Succeeded;

    private async Task<IActionResult> ConcluirAsync(Usuario eu, string[]? codigos)
    {
        CodigosNovos = codigos;
        await login.RefreshSignInAsync(eu);
        return RedirectToPage();
    }

    private Task<IActionResult> RecusarAsync(Usuario eu, string erro)
    {
        ModelState.AddModelError("", erro);
        return MostrarAsync(eu);
    }

    private async Task<IActionResult> MostrarAsync(Usuario eu)
    {
        Ligada = eu.TwoFactorEnabled;
        if (Ligada)
        {
            CodigosRestantes = await pessoas.CountRecoveryCodesAsync(eu);
            Continuar = Telas.Do(User).FirstOrDefault()?.Endereco ?? "/";
            return Page();
        }

        var chave = await pessoas.GetAuthenticatorKeyAsync(eu);
        if (string.IsNullOrEmpty(chave))
        {
            await pessoas.ResetAuthenticatorKeyAsync(eu);
            // Criar a chave troca o carimbo de segurança; sem renovar o cookie, a própria pessoa cairia.
            await login.RefreshSignInAsync(eu);
            chave = (await pessoas.GetAuthenticatorKeyAsync(eu))!;
        }

        var emissor = Uri.EscapeDataString((await lojas.ObterAsync()).Nome);
        EnderecoDoAplicativo =
            $"otpauth://totp/{emissor}:{Uri.EscapeDataString(eu.UserName!)}?secret={chave}&issuer={emissor}&digits=6";
        Chave = string.Join(' ', chave.Chunk(4).Select(p => new string(p)));
        var qr = QrCode.EncodeText(EnderecoDoAplicativo, QrCode.Ecc.Medium);
        QrDesenho = qr.ToGraphicsPath(Margem);
        QrTamanho = qr.Size + 2 * Margem;
        return Page();
    }
}
