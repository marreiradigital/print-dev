using System.Runtime.InteropServices;
using PrintDev.Core.Interop;

namespace PrintDev.Core.Screens;

/// <summary>
/// Posiciona janelas em pixels físicos.
/// <para>
/// Existe porque as propriedades de posição e tamanho do WPF são unidades independentes
/// de dispositivo: o mesmo número significa uma quantidade de pixels diferente em cada
/// monitor, conforme a escala. Uma janela que precisa cobrir um monitor <b>exatamente</b>
/// — como as do seletor — tem de ser posicionada por fora, com os números reais.
/// </para>
/// </summary>
public static class WindowPlacement
{
    /// <summary>
    /// Põe a janela sobre o retângulo indicado, acima das demais, sem roubar o foco.
    /// </summary>
    public static bool PlaceOnTop(IntPtr window, PixelRect bounds)
    {
        if (window == IntPtr.Zero || bounds.IsEmpty)
        {
            return false;
        }

        return NativeMethods.SetWindowPos(
            window,
            NativeMethods.HWND_TOPMOST,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
    }

    /// <summary>
    /// Move a janela para o ponto indicado, em pixels físicos, sem mudar o tamanho e
    /// sem roubar o foco.
    /// </summary>
    public static bool MoveTo(IntPtr window, int left, int top)
        => window != IntPtr.Zero && NativeMethods.SetWindowPos(
            window,
            NativeMethods.HWND_TOPMOST,
            left,
            top,
            0,
            0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

    /// <summary>
    /// Move a janela sem mexer na ordem das outras.
    /// <para>
    /// É a que serve para animar. <see cref="MoveTo"/> repõe a janela na frente de tudo a
    /// cada chamada, e um aviso se ajeitando na pilha pulava por cima do seletor aberto.
    /// </para>
    /// </summary>
    public static bool SlideTo(IntPtr window, int left, int top)
        => window != IntPtr.Zero && NativeMethods.SetWindowPos(
            window,
            IntPtr.Zero,
            left,
            top,
            0,
            0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

    /// <summary>
    /// Faz a janela aceitar cliques sem nunca ficar ativa.
    /// <para>
    /// Mostrar sem ativar não basta: o primeiro clique num botão ativaria a janela e
    /// tiraria o foco de onde a pessoa está digitando. Copiar o caminho pelo aviso e colar
    /// no terminal exigia clicar de volta no terminal antes.
    /// </para>
    /// <para>
    /// Marca também como janela de ferramenta, o que a tira da lista de janelas que o
    /// seletor oferece para capturar.
    /// </para>
    /// </summary>
    public static void NeverActivate(IntPtr window)
    {
        if (window == IntPtr.Zero)
        {
            return;
        }

        long style = NativeMethods.GetWindowLongPtr(window, NativeMethods.GWL_EXSTYLE).ToInt64();
        style |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
        _ = NativeMethods.SetWindowLongPtr(window, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
    }

    /// <summary>
    /// Traz a janela para o primeiro plano.
    /// <para>
    /// O Windows costuma recusar isso para evitar que programas roubem o foco, mas
    /// aceita logo após o processo ter recebido um atalho global — que é exatamente a
    /// situação em que o seletor abre.
    /// </para>
    /// <para>
    /// Na captura com atraso não é: o último atalho foi há segundos, a pessoa mexeu em outro
    /// programa desde então e há um menu aberto lá, com o qual o Windows recusa <b>sempre</b>.
    /// Sem o foco, o <c>Esc</c> não cancelava o seletor. Nessa hora a tela já foi
    /// congelada, então o menu pode ser fechado; e um movimento de mouse de zero pixels
    /// devolve a este processo o direito que o atalho dava.
    /// </para>
    /// </summary>
    public static bool BringToFront(IntPtr window)
    {
        if (window == IntPtr.Zero)
        {
            return false;
        }

        if (NativeMethods.SetForegroundWindow(window) && NativeMethods.GetForegroundWindow() == window)
        {
            return true;
        }

        IntPtr front = NativeMethods.GetForegroundWindow();

        if (front != IntPtr.Zero)
        {
            NativeMethods.SendMessageTimeout(
                front, NativeMethods.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero, NativeMethods.SMTO_ABORTIFHUNG, 100, out _);
        }

        NativeMethods.MouseEvent(NativeMethods.MOUSEEVENTF_MOVE, 0, 0, 0, UIntPtr.Zero);
        return NativeMethods.SetForegroundWindow(window) && NativeMethods.GetForegroundWindow() == window;
    }

    /// <summary>
    /// Espera o que acabou de ser escondido sair mesmo da tela.
    /// <para>
    /// Esconder uma janela só avisa o compositor; ela continua visível até o próximo quadro.
    /// Capturar logo em seguida fotografa a janela que acabou de sumir. São dois quadros
    /// porque o primeiro pode já estar a caminho quando a janela foi escondida.
    /// </para>
    /// </summary>
    public static void WaitForCompositor()
    {
        _ = NativeMethods.DwmFlush();
        _ = NativeMethods.DwmFlush();
    }

    /// <summary>
    /// Trava o tamanho e a posição de uma janela maximizada na área de trabalho do
    /// monitor em que ela está, respondendo a <c>WM_GETMINMAXINFO</c>.
    /// <para>
    /// Resolve DOIS defeitos com uma solução só. Sem isto, uma janela sem moldura nativa,
    /// ao maximizar, cobre a barra de tarefas <b>e</b> sangra oito pixels para fora da
    /// tela em cada lado — porque o Windows a posiciona em (-8, -8) contando com a
    /// moldura que aqui não existe.
    /// </para>
    /// </summary>
    /// <param name="minimumWidth">
    /// Largura mínima em <b>pixels físicos</b>. O Windows não escala este valor: passá-lo
    /// em unidades independentes de dispositivo daria um mínimo errado em monitor com
    /// escala diferente de 100%.
    /// </param>
    /// <param name="minimumHeight">Altura mínima, em pixels físicos.</param>
    /// <returns>
    /// <see langword="true"/> quando os limites foram escritos — e só então a mensagem
    /// pode ser dada como tratada.
    /// </returns>
    public static bool ClampMaximizeToWorkArea(
        IntPtr window,
        IntPtr minMaxInfo,
        int minimumWidth,
        int minimumHeight)
    {
        if (window == IntPtr.Zero || minMaxInfo == IntPtr.Zero)
        {
            return false;
        }

        IntPtr monitor = NativeMethods.MonitorFromWindow(window, NativeMethods.MONITOR_DEFAULTTONEAREST);

        var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        var limits = Marshal.PtrToStructure<MINMAXINFO>(minMaxInfo);

        limits.MaxPosition.X = info.WorkArea.Left - info.Monitor.Left;
        limits.MaxPosition.Y = info.WorkArea.Top - info.Monitor.Top;
        limits.MaxSize.X = info.WorkArea.Right - info.WorkArea.Left;
        limits.MaxSize.Y = info.WorkArea.Bottom - info.WorkArea.Top;
        limits.MinTrackSize.X = minimumWidth;
        limits.MinTrackSize.Y = minimumHeight;

        Marshal.StructureToPtr(limits, minMaxInfo, fDeleteOld: true);
        return true;
    }

    /// <summary>
    /// Pede ao compositor do Windows para arredondar os cantos da janela.
    /// <para>
    /// E a alternativa a ligar transparencia por camada, que arredondaria por conta
    /// propria ao custo de desligar a aceleracao por hardware daquela janela. No
    /// Windows 10 nao ha efeito, e os cantos ficam retos - o que e aceitavel.
    /// </para>
    /// </summary>
    public static void RoundCorners(IntPtr window, bool small = false)
    {
        if (window == IntPtr.Zero || Environment.OSVersion.Version.Build < 22000)
        {
            return;
        }

        int preference = small ? NativeMethods.DWMWCP_ROUNDSMALL : NativeMethods.DWMWCP_ROUND;

        try
        {
            NativeMethods.DwmSetWindowAttribute(
                window,
                NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref preference,
                sizeof(int));
        }
        catch (Exception)
        {
            // Enfeite: em versao antiga do compositor a chamada simplesmente falha, e a
            // janela fica com canto reto. Nada aqui justifica derrubar o programa.
        }
    }
}
