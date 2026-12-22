using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using PrintDev.Core.Capture;
using PrintDev.Core.Screens;
using PrintDev.Theme;

namespace PrintDev.Capture;

/// <summary>
/// A contagem na tela antes de uma captura com atraso: um anel que se esvazia, com os
/// segundos dentro.
/// </summary>
public partial class CountdownWindow : Window
{
    /// <summary>
    /// Distância do cartão até a base da área de trabalho. É a mesma da barra de modos do
    /// seletor, que aparece no fim da contagem quase no mesmo lugar.
    /// </summary>
    private const double BottomMargin = 32;

    /// <summary>Quadros por segundo do anel. Ele anda menos de um pixel por quadro.</summary>
    private const int RingFrameRate = 30;

    private readonly TimeSpan _delay;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();

    /// <summary>O comprimento do anel, na unidade do tracejado: a espessura do traço.</summary>
    private readonly double _ringLength;

    private IntPtr _handle;

    /// <param name="delay">Quanto contar.</param>
    /// <param name="captureKey">O atalho que captura agora, sem esperar. Pode estar em branco.</param>
    /// <param name="cancelKey">O atalho que começou a contagem, e que também desiste dela.</param>
    internal CountdownWindow(TimeSpan delay, string captureKey, string cancelKey)
    {
        InitializeComponent();

        _delay = delay;
        Detail.Text = string.IsNullOrWhiteSpace(captureKey)
            ? "O seletor abre quando a contagem acabar."
            : $"O seletor abre no fim. {captureKey} abre já.";
        CloseButton.ToolTip = string.IsNullOrWhiteSpace(cancelKey) ? "Cancelar" : $"Cancelar ({cancelKey})";

        // Um traco e um vao do tamanho do anel inteiro: deslocar o tracejado esvazia o anel.
        _ringLength = Math.PI * (Ring.Width - Ring.StrokeThickness) / Ring.StrokeThickness;
        Ring.StrokeDashArray = [_ringLength, _ringLength];

        ShowTime(delay);
        CloseButton.Click += (_, _) => Leave();

        // Prioridade normal: a padrao do temporizador fica atras do desenho, e a contagem
        // atrasaria justamente enquanto o anel se move.
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => Step();
    }

    /// <summary>Chegou a zero.</summary>
    internal event EventHandler? Finished;

    /// <summary>Verdadeiro depois que a contagem acabou ou foi cancelada.</summary>
    internal bool IsOver { get; private set; }

    /// <summary>
    /// Entra em cena e começa a contar. A janela já foi mostrada, ainda invisível: só
    /// mostrada ela sabe o tamanho que tem.
    /// </summary>
    internal void Begin(MonitorInfo monitor)
    {
        Place(monitor);

        Motion.Animate(Root, OpacityProperty, 1, Motion.Enter);
        Motion.Animate(Rise, TranslateTransform.YProperty, 0, Motion.Enter);

        _clock.Start();
        _timer.Start();

        if (Motion.Enabled)
        {
            // Linear de proposito: o anel mede tempo, e com curva ele mentiria.
            var empty = new DoubleAnimation(0, -_ringLength, _delay);
            Timeline.SetDesiredFrameRate(empty, RingFrameRate);
            Ring.BeginAnimation(Shape.StrokeDashOffsetProperty, empty);
        }
    }

    /// <summary>A pessoa desistiu: sai de cena, e não acontece mais nada.</summary>
    internal void Leave()
    {
        if (IsOver)
        {
            return;
        }

        IsOver = true;
        _timer.Stop();
        Motion.Animate(Root, OpacityProperty, 0, Motion.Exit, done: Close);
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _handle = new WindowInteropHelper(this).Handle;
        WindowPlacement.NeverActivate(_handle);
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        IsOver = true;
        _timer.Stop();
        base.OnClosed(e);
    }

    /// <summary>No meio, embaixo, no monitor indicado. As contas são em pixels físicos.</summary>
    private void Place(MonitorInfo monitor)
    {
        PixelRect area = monitor.WorkArea;
        int width = (int)Math.Round(ActualWidth * monitor.ScaleX);
        int height = (int)Math.Round(ActualHeight * monitor.ScaleY);
        int margin = (int)Math.Round((BottomMargin - Root.ShadowRoom.Bottom) * monitor.ScaleY);

        WindowPlacement.MoveTo(_handle, area.Left + ((area.Width - width) / 2), area.Bottom - height - margin);
    }

    private void Step()
    {
        TimeSpan left = _delay - _clock.Elapsed;

        if (left > TimeSpan.Zero)
        {
            ShowTime(left);
            return;
        }

        IsOver = true;
        _timer.Stop();
        Finished?.Invoke(this, EventArgs.Empty);
    }

    private void ShowTime(TimeSpan left)
    {
        int seconds = CaptureDelay.Remaining(left);
        Number.Text = seconds.ToString(CultureInfo.InvariantCulture);

        // Sem animacao no Windows, o anel acompanha o numero, de segundo em segundo.
        if (!Motion.Enabled)
        {
            Ring.StrokeDashOffset = -_ringLength * (1 - (seconds / _delay.TotalSeconds));
        }
    }
}
