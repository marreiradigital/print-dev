namespace PrintDev.Core.Screens;

/// <summary>
/// Empilha avisos a partir do canto inferior direito de um monitor.
/// <para>
/// Soma a altura de <b>cada um</b>. Multiplicar a altura do próprio aviso pela posição dele
/// na pilha só dá certo quando todos têm a mesma: um aviso com mensagem de duas linhas
/// ficava por cima do vizinho.
/// </para>
/// </summary>
public static class CornerStack
{
    /// <summary>Calcula o lugar de cada aviso, em pixels físicos.</summary>
    /// <param name="area">Área útil do monitor.</param>
    /// <param name="margin">Distância até as bordas.</param>
    /// <param name="gap">Espaço entre um aviso e o de cima.</param>
    /// <param name="sizes">Os tamanhos, do mais perto do canto para o mais longe.</param>
    public static IReadOnlyList<PixelRect> Arrange(
        PixelRect area,
        int margin,
        int gap,
        IReadOnlyList<(int Width, int Height)> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);

        var placed = new List<PixelRect>(sizes.Count);
        int bottom = area.Bottom - margin;

        foreach ((int width, int height) in sizes)
        {
            placed.Add(new PixelRect(area.Right - margin - width, bottom - height, width, height));
            bottom -= height + gap;
        }

        return placed;
    }
}
