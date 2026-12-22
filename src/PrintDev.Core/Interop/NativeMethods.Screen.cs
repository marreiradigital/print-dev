using System.Runtime.InteropServices;

namespace PrintDev.Core.Interop;

/// <summary>
/// Assinaturas usadas para enumerar monitores e capturar a tela.
/// </summary>
internal static partial class NativeMethods
{
    // ---- Métricas do desktop virtual (em pixels físicos sob PerMonitorV2) ----
    internal const int SM_XVIRTUALSCREEN = 76;
    internal const int SM_YVIRTUALSCREEN = 77;
    internal const int SM_CXVIRTUALSCREEN = 78;
    internal const int SM_CYVIRTUALSCREEN = 79;

    /// <summary>Sinalizador de monitor principal em <see cref="MONITORINFOEX.Flags"/>.</summary>
    internal const uint MONITORINFOF_PRIMARY = 1;

    /// <summary>Devolve o monitor mais próximo quando o ponto não está em nenhum.</summary>
    internal const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>PPP efetivo, o que o usuário escolheu nas configurações de vídeo.</summary>
    internal const int MDT_EFFECTIVE_DPI = 0;

    /// <summary>Cópia direta de pixels, sem combinação.</summary>
    internal const uint SRCCOPY = 0x00CC0020;

    /// <summary>Cores do bitmap dadas diretamente, sem paleta.</summary>
    internal const uint DIB_RGB_COLORS = 0;

    /// <summary>Retângulo real da janela, sem a sombra desenhada pelo compositor.</summary>
    internal const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    /// <summary>Janela existe mas está oculta (comum em aplicativos da Store).</summary>
    internal const int DWMWA_CLOAKED = 14;

    internal delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT clip, IntPtr data);

    [DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);

    [DllImport("user32.dll")]
    internal static extern IntPtr MonitorFromPoint(POINT point, uint flags);

    [DllImport("user32.dll")]
    internal static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    /// <summary>
    /// Devolve ao sistema as páginas de memória que o processo não está usando.
    /// <para>
    /// Com <c>-1</c> nos dois tamanhos, o Windows entende "corte para o mínimo": as
    /// páginas voltam quando forem tocadas de novo.
    /// </para>
    /// </summary>
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

    [DllImport("kernel32.dll")]
    internal static extern IntPtr GetCurrentProcess();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out POINT point);

    /// <summary>
    /// Onde o cursor estava quando a mensagem que está sendo tratada foi gerada. Em
    /// <c>DWORD</c>: x na palavra baixa e y na alta, cada um com sinal.
    /// </summary>
    [DllImport("user32.dll")]
    internal static extern uint GetMessagePos();

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr window, out RECT rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
    internal static extern int GetWindowText(IntPtr window, [Out] char[] text, int maxCount);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    internal static extern int ReleaseDC(IntPtr window, IntPtr hdc);

    [DllImport("shcore.dll")]
    internal static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out RECT value, int size);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    // ---- GDI ----

    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateDIBSection(
        IntPtr hdc,
        ref BITMAPINFOHEADER header,
        uint usage,
        out IntPtr bits,
        IntPtr section,
        uint offset);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr gdiObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool BitBlt(
        IntPtr destination,
        int destinationX,
        int destinationY,
        int width,
        int height,
        IntPtr source,
        int sourceX,
        int sourceY,
        uint rasterOperation);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteObject(IntPtr gdiObject);

    /// <summary>
    /// Esvazia a fila de desenho do GDI desta thread. A documentação do
    /// <c>CreateDIBSection</c> pede isto antes de ler os bits diretamente.
    /// </summary>
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteDC(IntPtr hdc);

    /// <summary>Janela raiz da hierarquia.</summary>
    internal const uint GA_ROOT = 2;

    /// <summary>Índice do estilo estendido em GetWindowLong.</summary>
    internal const int GWL_EXSTYLE = -20;

    /// <summary>Janela de ferramenta: não aparece na barra de tarefas.</summary>
    internal const int WS_EX_TOOLWINDOW = 0x00000080;

    /// <summary>Janela que recebe clique sem ficar ativa: o foco continua onde estava.</summary>
    internal const int WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Janela transparente a cliques.</summary>
    internal const int WS_EX_TRANSPARENT = 0x00000020;

    internal delegate bool EnumWindowsProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    internal static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    internal static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    /// <summary>Lê o estilo estendido. Envolve a versão de 64 bits.</summary>
    internal static int GetWindowLong(IntPtr window, int index)
        => (int)GetWindowLongPtr(window, index).ToInt64();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    /// <summary>Mantém a janela acima das demais.</summary>
    internal static readonly IntPtr HWND_TOPMOST = new(-1);

    internal const uint SWP_NOSIZE = 0x0001;
    internal const uint SWP_NOZORDER = 0x0004;
    internal const uint SWP_NOACTIVATE = 0x0010;
    internal const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr window);

    /// <summary>Manda a janela largar o que estiver no meio: menu aberto, arrasto, captura do mouse.</summary>
    internal const uint WM_CANCELMODE = 0x001F;

    /// <summary>Desiste se a janela não estiver respondendo.</summary>
    internal const uint SMTO_ABORTIFHUNG = 0x0002;

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    internal static extern IntPtr SendMessageTimeout(
        IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint milliseconds, out IntPtr result);

    internal const uint MOUSEEVENTF_MOVE = 0x0001;

    [DllImport("user32.dll", EntryPoint = "mouse_event")]
    internal static extern void MouseEvent(uint flags, int dx, int dy, uint data, UIntPtr extraInfo);

    /// <summary>Espera o compositor pôr na tela o que já foi pedido.</summary>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmFlush();

    /// <summary>Cede o direito de primeiro plano a qualquer processo.</summary>
    internal const int ASFW_ANY = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>Preferencia de canto arredondado (Windows 11).</summary>
    internal const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    internal const int DWMWCP_ROUND = 2;
    internal const int DWMWCP_ROUNDSMALL = 3;

    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
