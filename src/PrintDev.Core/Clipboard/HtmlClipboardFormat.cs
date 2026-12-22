using System.Globalization;
using System.Text;

namespace PrintDev.Core.Clipboard;

/// <summary>
/// Monta o conteúdo do formato HTML da área de transferência.
/// <para>
/// É um texto com um cabeçalho que diz onde a parte que interessa começa e termina. As
/// posições são em <b>bytes</b> de UTF-8, e não em letras: contadas em letras, um nome com
/// acento faz o programa que cola cortar o fim da marcação.
/// </para>
/// </summary>
public static class HtmlClipboardFormat
{
    /// <summary>O nome com que o formato é registrado no Windows.</summary>
    public const string Name = "HTML Format";

    private const string Before = "<html><body>\r\n<!--StartFragment-->";
    private const string After = "<!--EndFragment-->\r\n</body></html>";

    /// <summary>Embrulha a marcação, já com o nulo que encerra o texto.</summary>
    public static byte[] Build(string fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        // Largura fixa nos numeros: o cabecalho tem o mesmo tamanho com qualquer valor, e
        // da para medi-lo antes de conhecer as posicoes.
        int html = Header(0, 0, 0, 0).Length;
        int start = html + Before.Length;
        int end = start + Encoding.UTF8.GetByteCount(fragment);

        return Encoding.UTF8.GetBytes(Header(html, end + After.Length, start, end) + Before + fragment + After + "\0");
    }

    private static string Header(int html, int htmlEnd, int start, int end)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"Version:0.9\r\nStartHTML:{html:D10}\r\nEndHTML:{htmlEnd:D10}\r\nStartFragment:{start:D10}\r\nEndFragment:{end:D10}\r\n");
}
