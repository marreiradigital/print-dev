using PrintDev.Core.Capture;
using PrintDev.Core.Configuration;

namespace PrintDev.Tests.Capture;

public sealed class CaptureDelayTests
{
    /// <summary>
    /// Todo arquivo gravado até a 0.1.6 tem zero nesta opção, que ninguém lia. Se zero
    /// valesse como zero, a captura com atraso não atrasaria nada para quem atualizou.
    /// </summary>
    [Theory]
    [InlineData(0, 3000)]
    [InlineData(-5, 3000)]
    [InlineData(5000, 5000)]
    [InlineData(200, 1000)]
    [InlineData(600_000, 30_000)]
    public void Le_o_atraso_com_os_limites(int stored, int expected)
        => Assert.Equal(expected, CaptureDelay.From(new CaptureSettings { DelayBeforeCaptureMs = stored }).TotalMilliseconds);

    [Fact]
    public void Sem_escolha_nenhuma_sao_tres_segundos()
        => Assert.Equal(TimeSpan.FromSeconds(3), CaptureDelay.From(new CaptureSettings()));

    [Theory]
    [InlineData(3000, 3)]
    [InlineData(2999, 3)]
    [InlineData(2001, 3)]
    [InlineData(2000, 2)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    [InlineData(-40, 0)]
    public void O_numero_na_tela_so_chega_a_zero_na_hora_da_captura(int leftMs, int shown)
        => Assert.Equal(shown, CaptureDelay.Remaining(TimeSpan.FromMilliseconds(leftMs)));
}
