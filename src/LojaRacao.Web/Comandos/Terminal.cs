using System.Text;

namespace LojaRacao.Web.Comandos;

public static class Terminal
{
    public static string Perguntar(string pergunta)
    {
        Console.Write(pergunta + ": ");
        return Console.ReadLine()?.Trim() ?? "";
    }

    /// <summary>Pede a senha duas vezes, sem mostrar. Nulo quando as duas não são iguais.</summary>
    public static string? PedirSenha(string pergunta)
    {
        var senha = LerSemMostrar(pergunta);
        return LerSemMostrar("Repita a senha") == senha ? senha : null;
    }

    private static string LerSemMostrar(string pergunta)
    {
        Console.Write(pergunta + ": ");
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";

        var senha = new StringBuilder();
        while (Console.ReadKey(intercept: true) is var tecla && tecla.Key != ConsoleKey.Enter)
        {
            if (tecla.Key == ConsoleKey.Backspace) senha.Length = Math.Max(0, senha.Length - 1);
            else if (!char.IsControl(tecla.KeyChar)) senha.Append(tecla.KeyChar);
        }
        Console.WriteLine();
        return senha.ToString();
    }
}
