using System.IO;
using System.Media;
using PrintDev.Core.Capture;
using PrintDev.Core.Configuration;
using Serilog;

namespace PrintDev.Capture;

/// <summary>
/// Toca o som de obturador quando a imagem é tirada da tela, se a pessoa ligou a opção.
/// </summary>
public sealed class CaptureSound
{
    private readonly ISettingsService _settings;
    private readonly ILogger _log;

    private readonly Lazy<SoundPlayer> _player =
        new(() => new SoundPlayer(new MemoryStream(ShutterSound.CreateWave())));

    public CaptureSound(ISettingsService settings, ILogger log)
    {
        _settings = settings;
        _log = log.ForContext<CaptureSound>();
    }

    /// <summary>Toca, se a opção estiver ligada.</summary>
    public void Play()
    {
        if (_settings.Current.Capture.PlaySound)
        {
            Preview();
        }
    }

    /// <summary>Toca de qualquer jeito: é como o painel mostra o que a opção liga.</summary>
    public void Preview()
        // Fora da thread de interface: a primeira vez abre o dispositivo de audio, e a
        // captura nao pode esperar por isso. Falhar aqui tambem nao pode custar a captura.
        => Task.Run(() =>
        {
            try
            {
                _player.Value.Play();
            }
            catch (Exception exception)
            {
                _log.Warning(exception, "Não consegui tocar o som de captura");
            }
        });
}
