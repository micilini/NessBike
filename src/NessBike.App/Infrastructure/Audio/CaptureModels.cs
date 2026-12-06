using NAudio.Wave;
using NessBike.Core.Signals;

namespace NessBike.App.Infrastructure.Audio;

public sealed record CaptureEndpoint(string Id, string Name, string State, string Format)
{
    public override string ToString() => $"{Name} · {State}";
}

public sealed record AudioPacket(byte[] Data, long DevicePosition, long QpcPosition, int Flags, long Generation);

public sealed record CaptureSnapshot(ChannelAnalysis Analysis, long Frames, long DroppedBuffers, string Format);

public sealed record CaptureMarker(long Frame, DateTime Utc, string Text);

/// <summary>Translates the actual backend format; unsupported formats fail explicitly.</summary>
public static class CaptureFormat
{
    public static SampleEncoding GetEncoding(WaveFormat format)
    {
        var tag = format.Encoding;
        if (format is WaveFormatExtensible extensible)
        {
            tag = extensible.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71")
                ? WaveFormatEncoding.IeeeFloat
                : extensible.SubFormat == new Guid("00000001-0000-0010-8000-00aa00389b71")
                    ? WaveFormatEncoding.Pcm : throw new NotSupportedException("Unsupported audio subformat.");
        }
        return (tag, format.BitsPerSample) switch
        {
            (WaveFormatEncoding.IeeeFloat, 32) => SampleEncoding.Float32,
            (WaveFormatEncoding.Pcm, 16) => SampleEncoding.Pcm16,
            (WaveFormatEncoding.Pcm, 24) => SampleEncoding.Pcm24,
            (WaveFormatEncoding.Pcm, 32) => SampleEncoding.Pcm32,
            _ => throw new NotSupportedException($"Unsupported audio format: {format}")
        };
    }
}
