using System.Runtime.InteropServices;
using PrintDev.Core.Capture;
using PrintDev.Core.Interop;
using PrintDev.Core.Screens;

namespace PrintDev.Tests.Capture;

public sealed class CursorPainterTests
{
    private const int GdiObjects = 0;

    /// <summary>
    /// O Windows devolve cópias dos dois bitmaps do ponteiro a cada consulta. Esquecer uma
    /// delas só aparece depois de milhares de capturas, quando o processo bate no limite de
    /// dez mil objetos e a sessão inteira começa a falhar.
    /// </summary>
    [Fact]
    public void Desenhar_muitas_vezes_nao_prende_objeto_do_GDI()
    {
        IntPtr screen = NativeMethods.GetDC(IntPtr.Zero);
        IntPtr memory = NativeMethods.CreateCompatibleDC(screen);

        try
        {
            var region = new PixelRect(0, 0, 64, 64);
            CursorPainter.Draw(memory, region);
            int before = GetGuiResources(NativeMethods.GetCurrentProcess(), GdiObjects);

            for (int i = 0; i < 2000; i++)
            {
                CursorPainter.Draw(memory, region);
            }

            int after = GetGuiResources(NativeMethods.GetCurrentProcess(), GdiObjects);

            // Folga para o que outros testes estejam fazendo ao mesmo tempo. Um vazamento de
            // verdade deixaria milhares.
            Assert.InRange(after - before, -200, 200);
        }
        finally
        {
            NativeMethods.DeleteDC(memory);
            _ = NativeMethods.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int kind);
}
