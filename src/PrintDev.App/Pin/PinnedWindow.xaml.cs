using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PrintDev.Core.Capture;
using PrintDev.Core.Runtime;
using PrintDev.Core.Screens;
using PrintDev.Theme;

namespace PrintDev.Pin;

/// <summary>
/// Uma captura fixada na tela, sempre por cima das outras janelas.
/// </summary>
public partial class PinnedWindow : Window
{
    private const double MinScale = 0.15;
    private const double MaxScale = 4.0;
    private const double MinOpacity = 0.25;

    /// <summary>Espessura da moldura, em unidades do WPF; igual à do XAML.</summary>
    private const double FrameThickness = 2;

    /// <summary>
    /// O espaço que a dica ocupa, medido. Ela só aparece se couber na imagem: alargando a
    /// janela, a captura abria com faixas dos lados e fora do lugar de onde saiu.
    /// </summary>
    private readonly Size _hintRoom;

    /// <summary>Menor que isto, o X taparia boa parte da imagem. Esc e o botão direito fecham.</summary>
    private const double CloseMinSide = 72;

    private readonly int _imageWidth;
    private readonly int _imageHeight;
    private readonly PixelRect? _origin;
    private readonly DispatcherTimer _hintTimer;
    private double _scale = 1;
    private double _dpi = 1;

    /// <param name="image">A imagem a fixar.</param>
    /// <param name="origin">
    /// Onde ela estava na tela, em pixels físicos. Com ele o pin abre exatamente em cima
    /// da área recortada — é o "fixar no lugar" do seletor. Sem ele, o Windows escolhe.
    /// </param>
    internal PinnedWindow(CapturedImage image, PixelRect? origin = null)
    {
        _origin = origin;

        // So as dimensoes ficam: os bytes crus ja viraram o bitmap da tela, e guarda-los
        // tambem dobraria o custo de cada pin enquanto ele estiver aberto.
        _imageWidth = image.Width;
        _imageHeight = image.Height;

        InitializeComponent();

        Hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _hintRoom = Hint.DesiredSize;

        Picture.Source = image.ToBitmapSource();
        ApplyScale();

        _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _hintTimer.Tick += (_, _) =>
        {
            _hintTimer.Stop();
            Hint.Visibility = Visibility.Collapsed;
        };

        Loaded += (_, _) => _hintTimer.Start();
        CloseButton.Click += (_, _) => Close();
    }

    /// <inheritdoc/>
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Motion.Animate(CloseFrame, OpacityProperty, 1, Motion.Quick);
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Motion.Animate(CloseFrame, OpacityProperty, 0, Motion.Exit);
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr handle = new WindowInteropHelper(this).Handle;
        WindowPlacement.RoundCorners(handle, small: true);

        _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        ApplyScale();

        // Medir outra vez. A janela nasce com barra de titulo, e so depois o WPF a retira;
        // a primeira medida acontece antes disso, com a largura minima que cabe os botoes
        // dela. Um recorte de menos de 136 pixels abria com faixas dos lados.
        InvalidateMeasure();
        UpdateLayout();

        MoveToOrigin();
    }

    /// <summary>
    /// Mudou de monitor, e a escala junto: a imagem continua um pixel por pixel de tela.
    /// </summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _dpi = newDpi.DpiScaleX;
        ApplyScale();
    }

    /// <summary>
    /// Põe a imagem exatamente sobre a área de onde ela saiu: a janela começa a moldura
    /// antes, para o primeiro pixel da imagem cair no primeiro pixel da área.
    /// </summary>
    private void MoveToOrigin()
    {
        if (_origin is not { } origin)
        {
            return;
        }

        // A escala do monitor PARA ONDE a janela vai. Neste ponto ela ainda esta no que o
        // Windows escolheu ao cria-la, e com escalas diferentes a imagem caia um pixel fora.
        double scale = VirtualDesktop.MonitorAt(VirtualDesktop.Enumerate(), origin.Left, origin.Top)?.ScaleX ?? _dpi;
        int frame = (int)Math.Round(FrameThickness * scale);
        WindowPlacement.MoveTo(new WindowInteropHelper(this).Handle, origin.Left - frame, origin.Top - frame);
    }

    /// <inheritdoc/>
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        // Aqui DragMove e o certo: a janela nao tem barra de titulo e nao precisa de
        // encaixe nem de menu de sistema - o arrasto e o unico gesto de mover que existe.
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        Close();
    }

    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Transparencia serve para comparar: com a captura semitransparente por cima
            // do que esta sendo feito, a diferenca entre os dois salta aos olhos.
            Opacity = Math.Clamp(Opacity + (e.Delta > 0 ? 0.08 : -0.08), MinOpacity, 1.0);
            return;
        }

        _scale = Math.Clamp(_scale * (e.Delta > 0 ? 1.1 : 1 / 1.1), MinScale, MaxScale);
        ApplyScale();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;

            case Key.D0 when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                _scale = 1;
                Opacity = 1;
                ApplyScale();
                break;

            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Tamanho da imagem na tela. Dividido pela escala do monitor: em 150%, uma unidade
    /// do WPF vale 1,5 pixel, e sem a divisão o pin saía uma vez e meia maior que a área
    /// de origem — e borrado, porque cada pixel virava um pixel e meio.
    /// </summary>
    private void ApplyScale()
    {
        Picture.Width = Math.Max(32 / _dpi, _imageWidth * _scale / _dpi);
        Picture.Height = Math.Max(32 / _dpi, _imageHeight * _scale / _dpi);

        // Recorte pequeno: a dica alargaria a janela para além da imagem.
        if (Picture.Width < _hintRoom.Width || Picture.Height < _hintRoom.Height * 2)
        {
            Hint.Visibility = Visibility.Collapsed;
        }

        CloseFrame.Visibility = Picture.Width < CloseMinSide || Picture.Height < CloseMinSide
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Picture.Source = null;
        WorkingSet.ReleaseSoon();
    }
}
