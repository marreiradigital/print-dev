using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace PrintDev.Controls;

/// <summary>
/// Um ícone de contorno, desenhado a partir de uma geometria em <c>Theme/Icons.xaml</c>.
/// <para>
/// Escala a <b>grade inteira</b> de 24 por 24, e não o contorno do desenho. Um
/// <see cref="System.Windows.Shapes.Path"/> com <c>Stretch</c> estica cada desenho até
/// encher a caixa: o X, que é pequeno na grade, saía do tamanho da nuvem, que a ocupa
/// inteira, e nenhum dos dois ficava com o peso do outro.
/// </para>
/// <para>
/// A cor é herdada do texto em volta, como a <c>currentColor</c> da web. Um botão que muda
/// de cor ao passar o mouse leva o ícone junto, sem ninguém escrever isso no template.
/// </para>
/// </summary>
public sealed class Icon : FrameworkElement
{
    /// <summary>Lado da grade em que os ícones foram desenhados.</summary>
    private const double Grid = 24;

    /// <summary>O desenho.</summary>
    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register(
            nameof(Data),
            typeof(Geometry),
            typeof(Icon),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Lado do ícone na tela.</summary>
    public static readonly DependencyProperty SizeProperty =
        DependencyProperty.Register(
            nameof(Size),
            typeof(double),
            typeof(Icon),
            new FrameworkPropertyMetadata(
                16d,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Espessura do traço <b>na tela</b>, qualquer que seja o tamanho do ícone.</summary>
    public static readonly DependencyProperty StrokeThicknessProperty =
        DependencyProperty.Register(
            nameof(StrokeThickness),
            typeof(double),
            typeof(Icon),
            new FrameworkPropertyMetadata(1.5, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Cor do traço, herdada do texto em volta.</summary>
    public static readonly DependencyProperty ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner(
            typeof(Icon),
            new FrameworkPropertyMetadata(
                Brushes.Black,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    static Icon()
    {
        // Icone e desenho: quem aceita clique e foco e o botao em volta dele.
        IsHitTestVisibleProperty.OverrideMetadata(typeof(Icon), new UIPropertyMetadata(false));
        FocusableProperty.OverrideMetadata(typeof(Icon), new UIPropertyMetadata(false));
    }

    /// <inheritdoc cref="DataProperty"/>
    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <inheritdoc cref="SizeProperty"/>
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="StrokeThicknessProperty"/>
    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    /// <inheritdoc cref="ForegroundProperty"/>
    public Brush? Foreground
    {
        get => (Brush?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Data is not { } data || Foreground is not { } brush || Size <= 0)
        {
            return;
        }

        double scale = Size / Grid;

        // O traco e dividido pela escala para sair na espessura pedida: dentro da
        // transformacao, ele encolheria junto com o desenho.
        var pen = new Pen(brush, StrokeThickness / scale)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };

        if (pen.CanFreeze)
        {
            pen.Freeze();
        }

        // Centralizado quando o container da mais espaco que o pedido.
        double x = Math.Max(0, (ActualWidth - Size) / 2);
        double y = Math.Max(0, (ActualHeight - Size) / 2);

        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        drawingContext.DrawGeometry(null, pen, data);
        drawingContext.Pop();
    }
}
