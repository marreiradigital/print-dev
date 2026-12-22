using System.Windows;
using System.Windows.Media;

namespace PrintDev.Controls;

/// <summary>
/// O que os controles do programa têm a mais que os do WPF: um ícone ao lado do rótulo e a
/// cor da camada de estado.
/// <para>
/// São propriedades anexadas, e não uma classe nova de botão, para o rótulo continuar sendo
/// texto puro em <c>Content</c>: é dele que o leitor de tela tira o nome do botão, e é ele
/// que o código troca quando a ação muda. E porque servem igual a um botão, a um item do
/// trilho de navegação e a uma ferramenta do editor.
/// </para>
/// </summary>
public static class Chrome
{
    /// <summary>O ícone, à esquerda do rótulo. Nulo não ocupa espaço nenhum.</summary>
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.RegisterAttached(
            "Icon",
            typeof(Geometry),
            typeof(Chrome),
            new FrameworkPropertyMetadata(null));

    /// <summary>Lado do ícone na tela.</summary>
    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.RegisterAttached(
            "IconSize",
            typeof(double),
            typeof(Chrome),
            new FrameworkPropertyMetadata(16d));

    /// <summary>
    /// A cor que cobre o controle quando o mouse passa por cima. A opacidade dela é que é
    /// animada: pincel vindo de dicionário é congelado, e animar a cor dele lança exceção.
    /// </summary>
    public static readonly DependencyProperty StateBrushProperty =
        DependencyProperty.RegisterAttached(
            "StateBrush",
            typeof(Brush),
            typeof(Chrome),
            new FrameworkPropertyMetadata(null));

    public static Geometry? GetIcon(DependencyObject element) => (Geometry?)element.GetValue(IconProperty);

    public static void SetIcon(DependencyObject element, Geometry? value) => element.SetValue(IconProperty, value);

    public static double GetIconSize(DependencyObject element) => (double)element.GetValue(IconSizeProperty);

    public static void SetIconSize(DependencyObject element, double value) => element.SetValue(IconSizeProperty, value);

    public static Brush? GetStateBrush(DependencyObject element) => (Brush?)element.GetValue(StateBrushProperty);

    public static void SetStateBrush(DependencyObject element, Brush? value) => element.SetValue(StateBrushProperty, value);
}
