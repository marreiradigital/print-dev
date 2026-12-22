using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using PrintDev.Core.Capture;
using PrintDev.Core.Clipboard;
using PrintDev.Core.Configuration;
using PrintDev.Core.Interop;
using PrintDev.Core.Screens;

namespace PrintDev.Tests.Clipboard;

public sealed class HtmlClipboardFormatTests
{
    private const string Path = @"C:\capturas\Tela de São João & Cia.png";

    /// <summary>
    /// As posições são em bytes. Contadas em letras, cada acento do nome comeria um
    /// caractere do fim da marcação.
    /// </summary>
    [Theory]
    [InlineData("<img src=\"a.png\">")]
    [InlineData("<img src=\"a.png\" alt=\"ação, 漢字 e 🎉\">")]
    [InlineData("")]
    public void As_posicoes_cercam_exatamente_a_marcacao(string fragment)
    {
        byte[] built = HtmlClipboardFormat.Build(fragment);
        string text = Encoding.UTF8.GetString(built);

        Assert.Equal(fragment, Slice(built, text, "StartFragment", "EndFragment"));

        string html = Slice(built, text, "StartHTML", "EndHTML");
        Assert.StartsWith("<html>", html, StringComparison.Ordinal);
        Assert.EndsWith("</html>", html, StringComparison.Ordinal);
        Assert.Equal(0, built[^1]);
    }

    [Fact]
    public void So_vai_quando_a_opcao_esta_ligada_e_ha_arquivo()
    {
        Assert.Null(Payload(new ClipboardSettings()).Html);
        Assert.Null(Payload(new ClipboardSettings { IncludeHtml = true }, path: null).Html);

        Assert.Equal(
            "<img src=\"file:///C:/capturas/Tela%20de%20S%C3%A3o%20Jo%C3%A3o%20&amp;%20Cia.png\" alt=\"Tela de São João &amp; Cia\">",
            Payload(new ClipboardSettings { IncludeHtml = true }).Html);
    }

    /// <summary>
    /// "Colar como caminho" e "colar como imagem" prometem um formato só. Com os extras
    /// junto, o primeiro anexava o arquivo e o segundo colava uma marcação quebrada.
    /// </summary>
    [Theory]
    [InlineData(ClipboardContent.Caminho)]
    [InlineData(ClipboardContent.Imagem)]
    public void Colagem_forcada_nao_leva_os_extras(ClipboardContent content)
    {
        ClipboardPayload payload = ClipboardPayload.ForCapture(
            Image(), Path, default, new ClipboardSettings { IncludeHtml = true, IncludeFileDrop = true }, content, extras: false);

        Assert.Null(payload.Html);
        Assert.False(payload.IncludeFileDrop);
    }

    /// <summary>Quem cola pega o primeiro formato que reconhece: a ordem é a regra do produto.</summary>
    [Fact]
    public void Os_formatos_saem_na_ordem_imagem_arquivo_html_texto()
    {
        var settings = new ClipboardSettings
        {
            IncludeHtml = true,
            IncludeFileDrop = true,
            Content = ClipboardContent.ImagemECaminhoParaTodos,
        };

        var blocks = new List<(uint Format, IntPtr Memory)>();

        try
        {
            ClipboardWriter.BuildBlocks(Payload(settings), blocks, includeText: true);

            Assert.Equal(
            [
                NativeMethods.RegisterClipboardFormat("PNG"),
                NativeMethods.CF_DIBV5,
                NativeMethods.CF_DIB,
                NativeMethods.CF_HDROP,
                NativeMethods.RegisterClipboardFormat("Preferred DropEffect"),
                NativeMethods.RegisterClipboardFormat("FileNameW"),
                NativeMethods.RegisterClipboardFormat("HTML Format"),
                NativeMethods.CF_UNICODETEXT,
            ],
            blocks.Select(block => block.Format));

            IntPtr html = blocks.Single(block => block.Format == NativeMethods.RegisterClipboardFormat("HTML Format")).Memory;
            string text = Marshal.PtrToStringUTF8(NativeMethods.GlobalLock(html))!;
            NativeMethods.GlobalUnlock(html);
            Assert.Contains("São João &amp; Cia", text, StringComparison.Ordinal);
        }
        finally
        {
            blocks.ForEach(block => NativeMethods.GlobalFree(block.Memory));
        }
    }

    private static string Slice(byte[] built, string text, string from, string to)
    {
        int Position(string key) => int.Parse(Regex.Match(text, key + ":(\\d{10})").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        return Encoding.UTF8.GetString(built, Position(from), Position(to) - Position(from));
    }

    private static ClipboardPayload Payload(ClipboardSettings settings, string? path = Path)
        => ClipboardPayload.ForCapture(Image(), path, default, settings, settings.Content);

    private static CapturedImage Image()
        => new(new byte[2 * 2 * CapturedImage.BytesPerPixel], new PixelRect(0, 0, 2, 2));
}
