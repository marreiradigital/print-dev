using System.Buffers.Binary;
using System.Text;

namespace PrintDev.Core.Capture;

/// <summary>
/// O som de obturador que confirma a captura.
/// <para>
/// São dois estalos curtos de ruído filtrado, como as duas cortinas de uma câmera. É
/// sintetizado, e não um arquivo de áudio, para o projeto não carregar um som de origem e
/// licença que ninguém lembra. A semente do ruído é fixa: o som é sempre o mesmo.
/// </para>
/// </summary>
public static class ShutterSound
{
    /// <summary>Amostras por segundo.</summary>
    public const int SampleRate = 44_100;

    private const double Seconds = 0.16;

    /// <summary>
    /// O pico, de zero a um. Baixo de propósito: o som confirma, e não assusta quem está de
    /// fone. Quem quiser mais alto tem o mixer do Windows.
    /// </summary>
    private const double Peak = 0.35;

    private const int HeaderBytes = 44;

    /// <summary>Monta o som como um arquivo WAV mono de 16 bits.</summary>
    public static byte[] CreateWave()
    {
        var samples = new double[(int)(SampleRate * Seconds)];

        // A cortina que abre, aguda e seca; a que fecha, mais grave e um pouco mais longa.
        AddSnap(samples, at: 0, frequency: 3200, decay: 0.005, gain: 1, seed: 0x9E3779B9);
        AddSnap(samples, at: 0.058, frequency: 1900, decay: 0.009, gain: 0.8, seed: 0x7F4A7C15);

        double loudest = samples.Max(Math.Abs);
        var wave = new byte[HeaderBytes + (samples.Length * sizeof(short))];
        WriteHeader(wave, samples.Length * sizeof(short));

        for (int i = 0; i < samples.Length; i++)
        {
            short value = (short)Math.Round(samples[i] / loudest * Peak * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(HeaderBytes + (i * sizeof(short))), value);
        }

        return wave;
    }

    /// <summary>
    /// Soma um estalo: ruído branco que morre depressa, passado por um filtro de faixa. Sem
    /// o filtro ele é um chiado; com ele, tem o corpo de uma peça batendo na outra.
    /// </summary>
    private static void AddSnap(double[] samples, double at, double frequency, double decay, double gain, uint seed)
    {
        const double sharpness = 1.1;
        const double attack = 0.0004;

        double omega = 2 * Math.PI * frequency / SampleRate;
        double alpha = Math.Sin(omega) / (2 * sharpness);
        double input = alpha / (1 + alpha);
        double back1 = -2 * Math.Cos(omega) / (1 + alpha);
        double back2 = (1 - alpha) / (1 + alpha);

        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        uint noise = seed;
        int start = (int)(at * SampleRate);

        for (int i = start; i < samples.Length; i++)
        {
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;

            double time = (i - start) / (double)SampleRate;
            double white = (noise / (double)uint.MaxValue * 2) - 1;
            double x0 = white * Math.Exp(-time / decay) * Math.Min(1, time / attack);
            double y0 = (input * (x0 - x2)) - (back1 * y1) - (back2 * y2);

            (x2, x1) = (x1, x0);
            (y2, y1) = (y1, y0);
            samples[i] += y0 * gain;
        }
    }

    private static void WriteHeader(Span<byte> wave, int dataBytes)
    {
        const short pcm = 1;
        const short mono = 1;
        const short bits = 16;
        const short frameBytes = mono * bits / 8;

        Encoding.ASCII.GetBytes("RIFF", wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave[4..], HeaderBytes - 8 + dataBytes);
        Encoding.ASCII.GetBytes("WAVEfmt ", wave[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(wave[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(wave[20..], pcm);
        BinaryPrimitives.WriteInt16LittleEndian(wave[22..], mono);
        BinaryPrimitives.WriteInt32LittleEndian(wave[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wave[28..], SampleRate * frameBytes);
        BinaryPrimitives.WriteInt16LittleEndian(wave[32..], frameBytes);
        BinaryPrimitives.WriteInt16LittleEndian(wave[34..], bits);
        Encoding.ASCII.GetBytes("data", wave[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(wave[40..], dataBytes);
    }
}
