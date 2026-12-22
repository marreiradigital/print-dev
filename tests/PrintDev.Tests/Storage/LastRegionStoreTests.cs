using PrintDev.Core.Infrastructure;
using PrintDev.Core.Screens;
using PrintDev.Core.Storage;

namespace PrintDev.Tests.Storage;

public sealed class LastRegionStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("printdev-regiao-").FullName;
    private readonly AppPaths _paths;

    public LastRegionStoreTests() => _paths = new AppPaths(_root, _root, _root);

    [Fact]
    public void Sobrevive_a_uma_nova_execucao()
    {
        var region = new PixelRect(-1366, 40, 620, 380);

        Store().Write(region);

        Assert.Equal(region, Store().Read());
    }

    [Fact]
    public void A_regiao_vazia_apaga_a_guardada()
    {
        Store().Write(new PixelRect(1, 2, 3, 4));
        Store().Write(PixelRect.Empty);

        Assert.True(Store().Read().IsEmpty);
        Assert.Empty(Directory.EnumerateFiles(_root, "*.json", SearchOption.AllDirectories));
    }

    [Fact]
    public void Arquivo_ausente_ou_estragado_e_so_falta_de_atalho()
    {
        Assert.True(Store().Read().IsEmpty);

        Store().Write(new PixelRect(1, 2, 3, 4));
        File.WriteAllText(Directory.EnumerateFiles(_root, "*.json", SearchOption.AllDirectories).Single(), "{ meio arquivo");

        Assert.True(Store().Read().IsEmpty);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private LastRegionStore Store() => new(_paths, Serilog.Core.Logger.None);
}
