using System.Windows.Media;

namespace PrintDev.Overlay;

/// <summary>
/// Um visual que desenha sem suavizar: borda na grade de pixels e imagem ampliada com o
/// pixel quadrado.
/// <para>
/// Precisa ser uma classe. Num <see cref="DrawingVisual"/> cru, <c>RenderOptions</c> é
/// aceito e <b>ignorado</b>: quem o repassa para o motor de desenho é o
/// <see cref="System.Windows.UIElement"/>, e estas propriedades só são alcançáveis por
/// herança.
/// </para>
/// </summary>
internal sealed class SharpVisual : DrawingVisual
{
    public SharpVisual()
    {
        VisualEdgeMode = EdgeMode.Aliased;
        VisualBitmapScalingMode = BitmapScalingMode.NearestNeighbor;
    }
}
