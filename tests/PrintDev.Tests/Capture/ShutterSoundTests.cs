using System.Buffers.Binary;
using System.Text;
using PrintDev.Core.Capture;

namespace PrintDev.Tests.Capture;

public sealed class ShutterSoundTests
{
    private readonly byte[] _wave = ShutterSound.CreateWave();

    [Fact]
    public void E_um_wav_que_o_Windows_aceita()
    {
        Assert.Equal("RIFF", Encoding.ASCII.GetString(_wave, 0, 4));
        Assert.Equal("WAVEfmt ", Encoding.ASCII.GetString(_wave, 8, 8));
        Assert.Equal("data", Encoding.ASCII.GetString(_wave, 36, 4));
        Assert.Equal(_wave.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(_wave.AsSpan(4)));
        Assert.Equal(_wave.Length - 44, BinaryPrimitives.ReadInt32LittleEndian(_wave.AsSpan(40)));
    }

    /// <summary>
    /// Alto o bastante para se ouvir, baixo o bastante para não assustar, e sem estalo no
    /// fim: terminar longe do zero soa como defeito.
    /// </summary>
    [Fact]
    public void E_curto_discreto_e_termina_em_silencio()
    {
        double[] samples = [.. Samples()];

        Assert.InRange(samples.Length / (double)ShutterSound.SampleRate, 0.05, 0.2);
        Assert.InRange(samples.Max(Math.Abs), 0.25, 0.4);
        Assert.InRange(samples[^400..].Max(Math.Abs), 0, 0.01);
    }

    [Fact]
    public void E_sempre_o_mesmo_som() => Assert.Equal(_wave, ShutterSound.CreateWave());

    private IEnumerable<double> Samples()
    {
        for (int i = 44; i < _wave.Length; i += 2)
        {
            yield return BinaryPrimitives.ReadInt16LittleEndian(_wave.AsSpan(i)) / (double)short.MaxValue;
        }
    }
}
