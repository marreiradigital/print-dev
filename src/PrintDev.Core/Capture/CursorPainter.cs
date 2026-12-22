using System.Runtime.InteropServices;
using PrintDev.Core.Interop;
using PrintDev.Core.Screens;

namespace PrintDev.Core.Capture;

/// <summary>
/// Desenha o ponteiro do mouse por cima da captura.
/// <para>
/// O ponteiro não faz parte da imagem da tela: o Windows o compõe à parte, e copiar a tela
/// nunca o traz. Quem quer mostrar <i>onde clicar</i> precisa que ele seja desenhado.
/// </para>
/// </summary>
internal static class CursorPainter
{
    /// <summary>
    /// Desenha o ponteiro de agora num contexto que representa <paramref name="region"/>.
    /// Ponteiro escondido, ou fora da área, não desenha nada.
    /// </summary>
    /// <returns><see langword="true"/> quando desenhou.</returns>
    public static bool Draw(IntPtr hdc, PixelRect region)
    {
        var info = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() };

        if (!NativeMethods.GetCursorInfo(ref info)
            || (info.Flags & NativeMethods.CURSOR_SHOWING) == 0
            || info.Cursor == IntPtr.Zero
            || !NativeMethods.GetIconInfo(info.Cursor, out ICONINFO icon))
        {
            return false;
        }

        // GetIconInfo entrega copias dos dois bitmaps. Um por captura, nunca apagado, e o
        // processo esbarra no limite de objetos do GDI depois de alguns milhares.
        if (icon.Mask != IntPtr.Zero)
        {
            NativeMethods.DeleteObject(icon.Mask);
        }

        if (icon.Color != IntPtr.Zero)
        {
            NativeMethods.DeleteObject(icon.Color);
        }

        // A posicao do sistema e a do ponto que clica, e nao a do canto do desenho.
        int left = info.Position.X - icon.HotspotX - region.Left;
        int top = info.Position.Y - icon.HotspotY - region.Top;

        // Tamanho zero e o tamanho do proprio desenho: quem usa o ponteiro ampliado das
        // configuracoes de acessibilidade o quer ampliado na captura tambem.
        return NativeMethods.DrawIconEx(hdc, left, top, info.Cursor, 0, 0, 0, IntPtr.Zero, NativeMethods.DI_NORMAL);
    }
}
