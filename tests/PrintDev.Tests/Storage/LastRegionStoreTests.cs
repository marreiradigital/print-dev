using PrintDev.Core.Infrastructure;
using PrintDev.Core.Screens;
using PrintDev.Core.Storage;

namespace PrintDev.Tests.Storage;

public sealed class LastRegionStoreTests : IDisposable
{
    private static readonly RememberedRegion Some = new(new PixelRect(1, 2, 3, 4), [new PixelRect(0, 0, 1920, 1080)]);

    private readonly string _root = Directory.CreateTempSubdirectory("printdev-regiao-").FullName;
    private readonly AppPaths _paths;

    public LastRegionStoreTests() => _paths = new AppPaths(_root, _root, _root);

    [Fact]
    public void Sobrevive_a_uma_nova_execucao()
    {
        var area = new PixelRect(-1366, 40, 620, 380);
        PixelRect[] monitors = [new(-1366, 0, 1366, 768), new(0, 0, 1920, 1080)];

        Store().Write(new RememberedRegion(area, monitors));
        RememberedRegion? read = Store().Read();

        Assert.NotNull(read);
        Assert.Equal(area, read.Area);
        Assert.Equal(monitors, read.Monitors);
    }

    [Fact]
    public void Nenhuma_regiao_apaga_a_guardada()
    {
        Store().Write(Some);
        Store().Write(null);

        Assert.Null(Store().Read());
        Assert.Empty(Directory.EnumerateFiles(_root, "*.json", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("{ meio arquivo")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"esquerda":1,"topo":2,"largura":3,"altura":4}""")]
    public void Arquivo_ausente_ou_estragado_e_o_mesmo_que_nenhuma(string content)
    {
        Assert.Null(Store().Read());

        Store().Write(Some);
        File.WriteAllText(Directory.EnumerateFiles(_root, "*.json", SearchOption.AllDirectories).Single(), content);

        Assert.Null(Store().Read());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private LastRegionStore Store() => new(_paths, Serilog.Core.Logger.None);
}
