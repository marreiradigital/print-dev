using PrintDev.Core.Configuration;

namespace PrintDev.Core.Capture;

/// <summary>
/// Quanto a captura com atraso espera, já com os limites aplicados.
/// </summary>
public static class CaptureDelay
{
    /// <summary>O menor atraso: menos que isto não dá tempo de abrir nada.</summary>
    public const int MinimumSeconds = 1;

    /// <summary>O maior: além disto a pessoa já esqueceu que pediu.</summary>
    public const int MaximumSeconds = 30;

    /// <summary>O que vale para quem nunca escolheu.</summary>
    public const int DefaultSeconds = 3;

    /// <summary>
    /// Lê o atraso das configurações.
    /// <para>
    /// Zero vira o padrão. Até a 0.1.6 a opção existia no arquivo, com zero, e nenhum código a
    /// lia: todo <c>settings.json</c> de quem já usava o programa tem esse zero gravado, e
    /// ele não quer dizer "sem atraso".
    /// </para>
    /// </summary>
    public static TimeSpan From(CaptureSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.DelayBeforeCaptureMs <= 0
            ? TimeSpan.FromSeconds(DefaultSeconds)
            : TimeSpan.FromMilliseconds(Math.Clamp(
                settings.DelayBeforeCaptureMs,
                MinimumSeconds * 1000,
                MaximumSeconds * 1000));
    }

    /// <summary>
    /// Quantos segundos mostrar com este tempo restante. Arredonda para cima: o número só
    /// chega a zero quando a captura acontece, e não um segundo antes.
    /// </summary>
    public static int Remaining(TimeSpan left) => Math.Max(0, (int)Math.Ceiling(left.TotalSeconds));
}
