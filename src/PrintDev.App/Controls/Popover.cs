using System.Windows;
using System.Windows.Controls;

namespace PrintDev.Controls;

/// <summary>
/// Uma superfície que flutua sobre o resto: menu, lista suspensa, dica, aviso.
/// <para>
/// Existe para a sombra ficar certa em todos eles. São dois cuidados que cada lugar errava
/// do seu jeito quando montava a própria caixa:
/// </para>
/// <list type="bullet">
/// <item>
/// A janela por trás de um popup tem o tamanho do conteúdo, então a sombra precisa de uma
/// folga em volta ou é cortada numa linha reta. A folga é <see cref="ShadowRoom"/>.
/// </item>
/// <item>
/// Efeito aplicado no próprio cartão rasteriza tudo o que está dentro, e o texto sai
/// borrado. A sombra vem de uma caixa irmã, atrás, sem texto nenhum.
/// </item>
/// </list>
/// <para>
/// Quem posiciona o popup desconta a folga do deslocamento: sem isso o cartão aparece
/// recuado em relação ao botão que o abriu.
/// </para>
/// </summary>
public class Popover : ContentControl
{
    /// <summary>Folga em volta do cartão, onde a sombra é desenhada.</summary>
    public static readonly DependencyProperty ShadowRoomProperty =
        DependencyProperty.Register(
            nameof(ShadowRoom),
            typeof(Thickness),
            typeof(Popover),
            new FrameworkPropertyMetadata(default(Thickness), FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Raio dos cantos.</summary>
    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.Register(
            nameof(CornerRadius),
            typeof(CornerRadius),
            typeof(Popover),
            new FrameworkPropertyMetadata(default(CornerRadius), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Largura mínima <b>do cartão</b>, sem contar a folga da sombra. É o que deixa uma
    /// lista suspensa do tamanho exato do campo que a abriu.
    /// </summary>
    public static readonly DependencyProperty SurfaceMinWidthProperty =
        DependencyProperty.Register(
            nameof(SurfaceMinWidth),
            typeof(double),
            typeof(Popover),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <inheritdoc cref="ShadowRoomProperty"/>
    public Thickness ShadowRoom
    {
        get => (Thickness)GetValue(ShadowRoomProperty);
        set => SetValue(ShadowRoomProperty, value);
    }

    /// <inheritdoc cref="CornerRadiusProperty"/>
    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <inheritdoc cref="SurfaceMinWidthProperty"/>
    public double SurfaceMinWidth
    {
        get => (double)GetValue(SurfaceMinWidthProperty);
        set => SetValue(SurfaceMinWidthProperty, value);
    }
}
