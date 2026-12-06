using System.Globalization;
using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NessBike.Core.Signals;

namespace NessBike.App.Infrastructure.Audio;

/// <summary>Summarizes the saved WAV, never treating normalized audio amplitude as volts or pedal events.</summary>
public static class CaptureReport
{
    public static async Task WriteAsync(string folder, SignalSource source, long droppedBuffers)
    {
        using var reader = new WaveFileReader(Path.Combine(folder, "capture.wav"));
        var format = reader.WaveFormat;
        var encoding = CaptureFormat.GetEncoding(format);
        long frames = 0;
        var peaks = new double[format.Channels];
        var squares = new double[format.Channels];
        var clipped = new long[format.Channels];
        byte[] buffer = new byte[4096 * format.BlockAlign];
        int length;
        while ((length = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            int blockFrames = length / format.BlockAlign;
            for (int channel = 0; channel < format.Channels; channel++)
            {
                var analysis = AudioSamples.Analyze(buffer.AsSpan(0, length), encoding, format.Channels, channel);
                peaks[channel] = Math.Max(peaks[channel], analysis.Peak);
                squares[channel] += analysis.Rms * analysis.Rms * blockFrames;
                clipped[channel] += analysis.ClippedSamples;
            }
            frames += blockFrames;
        }
        var channels = Enumerable.Range(0, format.Channels).Select(channel => new
        {
            Channel = channel + 1, Samples = frames, Peak = peaks[channel],
            Rms = frames == 0 ? 0 : Math.Sqrt(squares[channel] / frames), ClippedSamples = clipped[channel]
        }).ToArray();
        int discontinuities = 0, timestampErrors = 0, positionJumps = 0;
        long? expectedPosition = null;
        foreach (string line in (await File.ReadAllLinesAsync(Path.Combine(folder, "packets.csv"))).Skip(1))
        {
            string[] fields = line.Split(',');
            long position = long.Parse(fields[0], CultureInfo.InvariantCulture);
            int flags = int.Parse(fields[2], CultureInfo.InvariantCulture);
            if ((flags & (int)AudioClientBufferFlags.DataDiscontinuity) != 0) discontinuities++;
            if ((flags & (int)AudioClientBufferFlags.TimestampError) != 0) timestampErrors++;
            if (expectedPosition is { } expected && position != expected) positionJumps++;
            expectedPosition = position + int.Parse(fields[3], CultureInfo.InvariantCulture);
        }
        var report = new
        {
            SchemaVersion = 1, Source = source.ToString(), FramesRecorded = frames,
            DurationSeconds = (double)frames / format.SampleRate, format.SampleRate,
            AmplitudeUnit = "Normalized full scale, not volts", Channels = channels,
            StreamDroppedBuffers = droppedBuffers, DiscontinuityFlags = discontinuities,
            TimestampErrorFlags = timestampErrors, PacketPositionJumps = positionJumps,
            EventDetection = "Audio diagnostics do not count pedal events", PhysicalValidation = "INCONCLUSIVE"
        };
        await File.WriteAllTextAsync(Path.Combine(folder, "analysis.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        string sourceLabel = source switch
        {
            SignalSource.Simulation => "SIMULATION", SignalSource.Replay => "WAV REPLAY",
            _ => "LIVE AUDIO CAPTURE — electrical source not verified"
        };
        string summary = string.Create(CultureInfo.GetCultureInfo("en-US"), $"""
            # NessBike audio diagnostics

            Source: **{sourceLabel}**.
            WAV: {frames} frames, {format.SampleRate} Hz, {format.Channels} channels, {(double)frames / format.SampleRate:F3} seconds.
            Buffers dropped during streaming: {droppedBuffers}.
            Discontinuity flags: {discontinuities}; timestamp errors: {timestampErrors}; position jumps: {positionJumps}.

            analysis.json summarizes each channel in the saved WAV separately. Amplitudes are normalized, not voltages.
            packets.csv preserves each packet's original position. Gaps are not filled with fabricated pulses.
            An initial discontinuity flag may indicate the start of the stream; inspect the recorded data to confirm.
            WAV recording is limited to three minutes; visualization and dropped-buffer tracking can continue longer.

            Audio diagnostics do not calculate pedal counts or workout metrics.
            This recording alone does not verify an electrical signal from the bike. Physical validation: INCONCLUSIVE.
            """);
        await File.WriteAllTextAsync(Path.Combine(folder, "summary.md"), summary);
    }
}
