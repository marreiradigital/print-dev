using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PrintDev.Core.Infrastructure;
using PrintDev.Core.Screens;
using Serilog;

namespace PrintDev.Core.Storage;

/// <summary>
/// Guarda a última região recortada entre uma execução e outra, para "repetir a última
/// região" continuar valendo depois de reiniciar o computador.
/// <para>
/// Fica em Local, e não junto das configurações: é a posição de um retângulo nos monitores
/// <b>desta</b> máquina, e acompanhar o perfil para outra não faria sentido.
/// </para>
/// </summary>
public sealed class LastRegionStore
{
    private const string FileName = "ultima-regiao.json";

    private readonly object _gate = new();
    private readonly string _file;
    private readonly ILogger _log;

    public LastRegionStore(IAppPaths paths, ILogger log)
    {
        ArgumentNullException.ThrowIfNull(paths);

        _file = Path.Combine(paths.CacheDirectory, FileName);
        _log = log.ForContext<LastRegionStore>();
    }

    /// <summary>Lê a região. Arquivo ausente ou ilegível devolve a vazia: é só um atalho.</summary>
    public PixelRect Read()
    {
        try
        {
            lock (_gate)
            {
                return File.Exists(_file) && JsonSerializer.Deserialize<Stored>(File.ReadAllText(_file)) is { } stored
                    ? new PixelRect(stored.Left, stored.Top, stored.Width, stored.Height)
                    : PixelRect.Empty;
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            _log.Debug(exception, "Última região ilegível; começando sem ela");
            return PixelRect.Empty;
        }
    }

    /// <summary>Grava a região. A vazia apaga o que estava guardado.</summary>
    public void Write(PixelRect region)
    {
        try
        {
            lock (_gate)
            {
                if (region.IsEmpty)
                {
                    File.Delete(_file);
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                File.WriteAllText(_file, JsonSerializer.Serialize(new Stored(region.Left, region.Top, region.Width, region.Height)));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Debug(exception, "Não consegui guardar a última região");
        }
    }

    private sealed record Stored(
        [property: JsonPropertyName("esquerda")] int Left,
        [property: JsonPropertyName("topo")] int Top,
        [property: JsonPropertyName("largura")] int Width,
        [property: JsonPropertyName("altura")] int Height);
}
