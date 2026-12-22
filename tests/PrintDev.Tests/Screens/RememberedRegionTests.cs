using PrintDev.Core.Screens;

namespace PrintDev.Tests.Screens;

/// <summary>
/// Repetir a última região vale enquanto o monitor dela estiver onde estava. Depois disso as
/// mesmas coordenadas são outra tela, e capturá-las daria uma imagem errada sem avisar.
/// </summary>
public sealed class RememberedRegionTests
{
    private static readonly PixelRect Notebook = new(0, 0, 1920, 1080);
    private static readonly PixelRect External = new(1920, 171, 1366, 768);

    [Fact]
    public void Vale_enquanto_os_monitores_nao_mudam()
        => Assert.True(In(External, 2000, 300).StillFits(Screens(Notebook, External)));

    [Fact]
    public void O_monitor_da_area_foi_desligado()
        => Assert.False(In(External, 2000, 300).StillFits(Screens(Notebook)));

    [Fact]
    public void O_monitor_da_area_mudou_de_resolucao()
        => Assert.False(In(Notebook, 100, 100).StillFits(Screens(new PixelRect(0, 0, 1280, 720), External)));

    [Fact]
    public void O_monitor_da_area_trocou_de_lado()
        => Assert.False(In(External, 2000, 300).StillFits(Screens(Notebook, new PixelRect(-1366, 171, 1366, 768))));

    /// <summary>A área está num monitor só: ligar ou desligar outro não a tira do lugar.</summary>
    [Fact]
    public void Outro_monitor_nao_importa()
        => Assert.True(In(Notebook, 100, 100).StillFits(Screens(Notebook)));

    [Fact]
    public void Entre_dois_monitores_precisa_dos_dois()
    {
        RememberedRegion across = RememberedRegion.Of(new PixelRect(1800, 300, 400, 200), Screens(Notebook, External));

        Assert.Equal(2, across.Monitors.Count);
        Assert.True(across.StillFits(Screens(Notebook, External)));
        Assert.False(across.StillFits(Screens(Notebook)));
    }

    /// <summary>Sem monitor conhecido não há como saber para onde a área aponta.</summary>
    [Fact]
    public void Fora_de_todos_nao_vale()
        => Assert.False(RememberedRegion.Of(new PixelRect(9000, 9000, 10, 10), Screens(Notebook)).StillFits(Screens(Notebook)));

    private static RememberedRegion In(PixelRect monitor, int left, int top)
    {
        RememberedRegion region = RememberedRegion.Of(new PixelRect(left, top, 200, 100), Screens(Notebook, External));
        Assert.Equal([monitor], region.Monitors);
        return region;
    }

    private static List<MonitorInfo> Screens(params PixelRect[] bounds)
        => [.. bounds.Select((b, i) => new MonitorInfo(new IntPtr(i + 1), $"DISPLAY{i + 1}", b, b, 96, 96, i == 0))];
}
