using System.Buffers.Binary;

namespace NessBike.Core.Signals;

/// <summary>Origin is preserved in every capture; artificial sources never validate hardware.</summary>
public enum SignalSource { RealCapture, Replay, Simulation }

/// <summary>Supported interleaved sample encodings, independent of the Windows backend.</summary>
public enum SampleEncoding { Pcm16, Pcm24, Pcm32, Float32 }

/// <summary>Decoded channel statistics and a bounded waveform for presentation.</summary>
public sealed record ChannelAnalysis(double Peak, double Rms, int ClippedSamples, float[] Waveform);

/// <summary>Decodes one selected channel without mixing or cancellation between channels.</summary>
public static class AudioSamples
{
    public static ChannelAnalysis Analyze(ReadOnlySpan<byte> data, SampleEncoding encoding, int channels, int channel)
    {
        if (channels < 1 || channel < 0 || channel >= channels)
            throw new ArgumentOutOfRangeException(nameof(channel));
        int width = encoding switch
        {
            SampleEncoding.Pcm16 => 2, SampleEncoding.Pcm24 => 3,
            SampleEncoding.Pcm32 or SampleEncoding.Float32 => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(encoding))
        };
        int stride = checked(width * channels);
        if (data.Length % stride != 0) throw new ArgumentException("Incomplete audio frame.", nameof(data));
        int count = data.Length / stride;
        float[] waveform = new float[Math.Min(256, count)];
        double peak = 0, sum = 0;
        int clipped = 0;
        for (int i = 0; i < count; i++)
        {
            var sample = data.Slice(i * stride + channel * width, width);
            double value = encoding switch
            {
                SampleEncoding.Pcm16 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768.0,
                SampleEncoding.Pcm24 => ((sample[0] | sample[1] << 8 | sample[2] << 16) << 8 >> 8) / 8388608.0,
                SampleEncoding.Pcm32 => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648.0,
                _ => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(sample))
            };
            if (!double.IsFinite(value)) throw new ArgumentException("Non-finite audio sample.", nameof(data));
            peak = Math.Max(peak, Math.Abs(value));
            sum += value * value;
            if (Math.Abs(value) >= .999) clipped++;
            if (i < waveform.Length) waveform[i] = (float)value;
        }
        return new(peak, count == 0 ? 0 : Math.Sqrt(sum / count), clipped, waveform);
    }
}
