using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PrintDev.Theme;

namespace PrintDev.Controls;

/// <summary>
/// Rolagem com a roda do mouse que desliza, em vez de pular de três em três linhas.
/// <para>
/// O WPF salta direto para a posição nova, e a cada clique da roda o olho perde o lugar.
/// Aqui a posição de chegada é a mesma — quem gira a roda anda o mesmo tanto —, só que o
/// caminho até ela aparece. Girar de novo no meio do movimento soma ao destino.
/// </para>
/// <para>
/// De quebra conserta um acidente: com o foco numa lista suspensa fechada, a roda trocava
/// o <b>valor</b> dela enquanto a pessoa só queria rolar a página. Quem trata a roda agora
/// é a página.
/// </para>
/// </summary>
public static class SmoothScroll
{
    /// <summary>Um clique de roda comum. Touchpad de precisão manda valores bem menores.</summary>
    private const int WheelNotch = 120;

    /// <summary>Altura de uma linha de texto, a unidade do ajuste "linhas por vez" do Windows.</summary>
    private const double LineHeight = 20;

    /// <summary>Liga a rolagem suave num <see cref="ScrollViewer"/>.</summary>
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(SmoothScroll),
            new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>
    /// A posição animada. O <c>VerticalOffset</c> é só leitura e não aceita animação; esta
    /// aceita, e repassa cada passo para o <see cref="ScrollViewer"/>.
    /// </summary>
    private static readonly DependencyProperty OffsetProperty =
        DependencyProperty.RegisterAttached(
            "Offset",
            typeof(double),
            typeof(SmoothScroll),
            new PropertyMetadata(0d, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));

    /// <summary>O movimento em andamento. Nulo com a área parada.</summary>
    private static readonly DependencyProperty GlideProperty =
        DependencyProperty.RegisterAttached("Glide", typeof(Glide), typeof(SmoothScroll), new PropertyMetadata(null));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer viewer)
        {
            return;
        }

        viewer.PreviewMouseWheel -= OnWheel;

        if ((bool)e.NewValue)
        {
            viewer.PreviewMouseWheel += OnWheel;
        }
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var viewer = (ScrollViewer)sender;

        if (e.Handled || !IsMine(viewer, e.OriginalSource as DependencyObject))
        {
            return;
        }

        // O giro e da pagina mesmo quando ela cabe inteira. Deixado passar, ele chegava a
        // lista suspensa que estivesse com o foco e trocava o valor dela.
        e.Handled = true;

        if (viewer.ScrollableHeight <= 0)
        {
            return;
        }

        int lines = SystemParameters.WheelScrollLines;
        double page = viewer.ViewportHeight;
        double notch = lines < 0 ? page : Math.Min(lines * LineHeight, page);
        double distance = -e.Delta / (double)WheelNotch * notch;

        var current = (Glide?)viewer.GetValue(GlideProperty);
        double destination = Math.Clamp((current?.Destination ?? viewer.VerticalOffset) + distance, 0, viewer.ScrollableHeight);

        // O touchpad de precisao ja manda o movimento quadro a quadro, com a inercia dele.
        // Animar por cima atrasaria o dedo.
        if (!Motion.Enabled || Math.Abs(e.Delta) < WheelNotch)
        {
            Settle(viewer, destination);
            return;
        }

        var glide = new Glide(destination);
        viewer.SetValue(GlideProperty, glide);

        Motion.Animate(
            viewer,
            OffsetProperty,
            destination,
            Motion.Enter,
            from: viewer.VerticalOffset,
            done: () =>
            {
                // Um giro novo pode ter comecado outro movimento, ate para o MESMO lugar (o
                // fim da pagina). Quem encerra e so o ultimo.
                if (ReferenceEquals(viewer.GetValue(GlideProperty), glide))
                {
                    Settle(viewer, destination);
                }
            });
    }

    /// <summary>
    /// Para na posição indicada e solta a animação. Sem soltar, ela continua segurando o
    /// último valor, e na próxima vez que a pessoa arrastasse a barra a página voltaria
    /// sozinha.
    /// </summary>
    private static void Settle(ScrollViewer viewer, double offset)
    {
        viewer.SetValue(GlideProperty, null);
        viewer.BeginAnimation(OffsetProperty, null);
        viewer.SetValue(OffsetProperty, offset);
        viewer.ScrollToVerticalOffset(offset);
    }

    /// <summary>
    /// O giro foi mesmo para esta área de rolagem. A lista suspensa aberta vive em outra
    /// janela, mas os eventos dela sobem pela página: sem esta conferência, rolar a lista
    /// rolava a página atrás dela.
    /// </summary>
    private static bool IsMine(ScrollViewer viewer, DependencyObject? source)
    {
        for (DependencyObject? node = source; node is not null; node = Parent(node))
        {
            if (ReferenceEquals(node, viewer))
            {
                return true;
            }

            if (node is ScrollViewer { ScrollableHeight: > 0 })
            {
                return false;
            }
        }

        return false;
    }

    private static DependencyObject? Parent(DependencyObject node)
        => node is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(node)
            : LogicalTreeHelper.GetParent(node);

    /// <summary>Uma rolagem em andamento e onde ela vai parar.</summary>
    private sealed class Glide(double destination)
    {
        public double Destination { get; } = destination;
    }
}
