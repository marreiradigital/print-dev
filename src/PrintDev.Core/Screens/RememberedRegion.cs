namespace PrintDev.Core.Screens;

/// <summary>
/// Uma área recortada, e os monitores em que ela estava.
/// <para>
/// A área é um retângulo nas coordenadas da área de trabalho inteira, e só aponta para o
/// mesmo lugar enquanto esses monitores continuarem onde estavam. Tirar o notebook da base
/// ou trocar a resolução faz as mesmas coordenadas caírem em outra tela, ou pela metade.
/// </para>
/// </summary>
/// <param name="Area">O retângulo, em pixels físicos.</param>
/// <param name="Monitors">A posição e o tamanho de cada monitor que a área tocava.</param>
public sealed record RememberedRegion(PixelRect Area, IReadOnlyList<PixelRect> Monitors)
{
    /// <summary>Junta a área aos monitores que ela toca agora.</summary>
    public static RememberedRegion Of(PixelRect area, IEnumerable<MonitorInfo> monitors)
        => new(area, [.. monitors.Select(m => m.Bounds).Where(bounds => !bounds.Intersect(area).IsEmpty)]);

    /// <summary>
    /// Se a área ainda aponta para o mesmo lugar. Só importam os monitores dela: ligar ou
    /// desligar outro não muda nada.
    /// </summary>
    public bool StillFits(IEnumerable<MonitorInfo> monitors)
    {
        HashSet<PixelRect> now = [.. monitors.Select(m => m.Bounds)];
        return Monitors.Count > 0 && Monitors.All(now.Contains);
    }
}
