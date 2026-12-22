using PrintDev.Core.Configuration;
using PrintDev.Core.Screens;
using Serilog;

namespace PrintDev.Capture;

/// <summary>
/// Cuida da contagem da captura com atraso: uma por vez, e sempre fora da tela antes de
/// qualquer captura.
/// </summary>
public sealed class CaptureCountdown
{
    private readonly ISettingsService _settings;
    private readonly ILogger _log;
    private CountdownWindow? _window;

    public CaptureCountdown(ISettingsService settings, ILogger log)
    {
        _settings = settings;
        _log = log.ForContext<CaptureCountdown>();
    }

    /// <summary>Se há uma contagem correndo.</summary>
    public bool IsRunning => _window is { IsOver: false };

    /// <summary>Conta e chama <paramref name="whenDone"/>, com a contagem já fora da tela.</summary>
    public void Start(TimeSpan delay, Action whenDone)
    {
        ArgumentNullException.ThrowIfNull(whenDone);
        Clear();

        // Onde a pessoa esta: e la que ela vai abrir o menu, e e la que ela vai olhar.
        if (VirtualDesktop.MonitorUnderCursor(VirtualDesktop.Enumerate()) is not { } monitor)
        {
            _log.Warning("Nenhum monitor encontrado sob o cursor.");
            return;
        }

        HotkeySettings keys = _settings.Current.Hotkeys;
        var window = new CountdownWindow(delay, keys.Capture, keys.DelayedCapture);
        _window = window;

        window.Closed += (_, _) =>
        {
            if (_window == window)
            {
                _window = null;
            }
        };

        window.Finished += (_, _) =>
        {
            Clear();
            whenDone();
        };

        window.Show();
        window.Begin(monitor);
        _log.Debug("Captura em {Segundos} s", delay.TotalSeconds);
    }

    /// <summary>A pessoa desistiu.</summary>
    public void Cancel() => _window?.Leave();

    /// <summary>
    /// Tira a contagem da tela agora. Ao voltar, ela já não aparece em imagem nenhuma.
    /// </summary>
    public void Clear()
    {
        if (_window is not { } window)
        {
            return;
        }

        window.Close();
        WindowPlacement.WaitForCompositor();
    }
}
