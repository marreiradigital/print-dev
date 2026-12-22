using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using PrintDev.Core.Screens;

namespace PrintDev.Controls;

/// <summary>
/// A moldura das janelas que desenham a própria barra de título: cantos do Windows 11,
/// maximizar sem cobrir a barra de tarefas e o botão que troca de desenho.
/// </summary>
internal static class WindowFrame
{
    private const int WM_GETMINMAXINFO = 0x0024;

    private const string MaximizeGlyph = "M 1,1 L 11,1 L 11,11 L 1,11 Z";
    private const string RestoreGlyph = "M 1,3.5 L 8.5,3.5 L 8.5,11 L 1,11 Z M 3.5,3.5 L 3.5,1 L 11,1 L 11,8.5 L 8.5,8.5";

    /// <summary>Liga a moldura. Chamar no construtor, depois de montar a janela.</summary>
    public static void Attach(Window window, Button maximize, Button? minimize = null)
    {
        maximize.Click += (_, _) => window.WindowState =
            window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        if (minimize is not null)
        {
            minimize.Click += (_, _) => window.WindowState = WindowState.Minimized;
        }

        window.StateChanged += (_, _) => ShowState(window, maximize);
        ShowState(window, maximize);

        window.SourceInitialized += (_, _) =>
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            WindowPlacement.RoundCorners(handle);
            HwndSource.FromHwnd(handle)?.AddHook(
                (IntPtr hwnd, int message, IntPtr _, IntPtr data, ref bool handled) => Hook(window, hwnd, message, data, ref handled));
        };
    }

    private static void ShowState(Window window, Button maximize)
    {
        bool maximized = window.WindowState == WindowState.Maximized;
        maximize.Tag = maximized ? RestoreGlyph : MaximizeGlyph;
        maximize.ToolTip = maximized ? "Restaurar" : "Maximizar";
    }

    /// <summary>
    /// Trata <c>WM_GETMINMAXINFO</c>.
    /// <para>
    /// Resolve DOIS defeitos com uma solução só. Sem isto, uma janela sem moldura
    /// nativa, ao maximizar, cobre a barra de tarefas <b>e</b> sangra oito pixels para
    /// fora da tela em cada lado — porque o Windows a posiciona em (-8, -8) contando com
    /// a moldura que aqui não existe. Travar o tamanho e a posição na área de trabalho do
    /// monitor corrige os dois.
    /// </para>
    /// </summary>
    private static IntPtr Hook(Window window, IntPtr hwnd, int message, IntPtr data, ref bool handled)
    {
        if (message == WM_GETMINMAXINFO)
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(window);

            handled = WindowPlacement.ClampMaximizeToWorkArea(
                hwnd,
                data,
                (int)(window.MinWidth * dpi.DpiScaleX),
                (int)(window.MinHeight * dpi.DpiScaleY));
        }

        return IntPtr.Zero;
    }
}
