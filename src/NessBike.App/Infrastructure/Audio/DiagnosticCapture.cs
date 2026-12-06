using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NessBike.Core.Signals;

namespace NessBike.App.Infrastructure.Audio;

/// <summary>Owns one explicit source and a bounded processing queue. Never follows the default device.</summary>
public sealed class DiagnosticCapture
{
    private WasapiRecorder? recorder;
    private MMDevice? device;
    private CancellationTokenSource? cancellation;
    private Channel<AudioPacket>? queue;
    private Task? producer;
    private Task? consumer;
    private long generation, dropped, frames;
    private int selectedChannel;
    private WaveFormat? format;
    private Exception? failure;
    private readonly List<CaptureMarker> markers = [];
    public CaptureSnapshot? Latest { get; private set; }
    public string? Folder { get; private set; }
    public bool Running => cancellation is not null;
    public string? Error => failure?.Message;

    public static IReadOnlyList<CaptureEndpoint> Enumerate(DataFlow flow = DataFlow.Capture)
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<CaptureEndpoint>();
        foreach (var endpoint in enumerator.EnumerateAudioEndPoints(flow, DeviceState.All))
        {
            using (endpoint)
            {
                string mix = "Format unavailable";
                if (endpoint.State == DeviceState.Active)
                {
                    using var client = endpoint.CreateAudioClient();
                    mix = client.MixFormat.ToString();
                }
                result.Add(new(endpoint.ID, endpoint.FriendlyName, endpoint.State.ToString(), mix));
            }
        }
        return result;
    }

    public async Task StartAsync(SignalSource source, string? endpointId, int channel, string? replayPath, bool record)
    {
        if (Running) throw new InvalidOperationException("Stop the current capture first.");
        selectedChannel = channel;
        failure = null;
        dropped = frames = 0;
        Latest = null;
        markers.Clear();
        generation++;
        Folder = record ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NessBike", "captures", FormattableString.Invariant($"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}")) : null;
        WaveFileReader? reader = null;
        try
        {
            if (source == SignalSource.RealCapture)
            {
                if (string.IsNullOrWhiteSpace(endpointId)) throw new InvalidOperationException("Select an audio input explicitly.");
                using var enumerator = new MMDeviceEnumerator();
                device = enumerator.GetDevice(endpointId);
                if (device.DataFlow != DataFlow.Capture) throw new InvalidOperationException("The selected device is not an audio capture input.");
                if (device.State != DeviceState.Active) throw new InvalidOperationException("Audio input unavailable. Refresh the device list and select an active input.");
                recorder = new WasapiRecorderBuilder().WithDevice(device).Build();
                format = recorder.WaveFormat;
            }
            else if (source == SignalSource.Replay)
            {
                reader = new WaveFileReader(replayPath ?? throw new InvalidOperationException("Select a WAV file."));
                format = reader.WaveFormat;
            }
            else format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
            _ = CaptureFormat.GetEncoding(format);
            if (channel < 0 || channel >= format.Channels) throw new InvalidOperationException(
                string.Create(CultureInfo.GetCultureInfo("en-US"), $"Choose an audio channel from 1 to {format.Channels}."));
            queue = Channel.CreateBounded<AudioPacket>(new BoundedChannelOptions(32) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
            cancellation = new CancellationTokenSource();
            long runGeneration = generation;
            consumer = Task.Run(() => ConsumeAsync(source, endpointId, record, runGeneration));
            if (recorder is not null)
            {
                long run = generation;
                recorder.DataAvailable += (buffer, flags, position, qpc) =>
                {
                    var bytes = buffer.ToArray();
                    if ((flags & AudioClientBufferFlags.Silent) != 0) Array.Clear(bytes);
                    if (!queue.Writer.TryWrite(new(bytes, position, qpc, (int)flags, run))) Interlocked.Increment(ref dropped);
                };
                recorder.RecordingStopped += (_, args) =>
                {
                    if (args.Exception is not null) failure = args.Exception;
                    queue.Writer.TryComplete();
                };
                recorder.StartRecording();
            }
            else producer = ProduceAsync(reader, generation, cancellation.Token);
            await Task.CompletedTask;
        }
        catch
        {
            reader?.Dispose();
            await StopAsync();
            throw;
        }
    }

    private async Task ProduceAsync(WaveFileReader? reader, long run, CancellationToken token)
    {
        using (reader)
        {
            try
            {
                long position = 0;
                int blockFrames = format!.SampleRate / 20;
                while (!token.IsCancellationRequested)
                {
                    byte[] bytes = new byte[blockFrames * format.BlockAlign];
                    int length = reader?.Read(bytes, 0, bytes.Length) ?? bytes.Length;
                    if (length == 0) break;
                    if (reader is null)
                        for (int i = 0; i < blockFrames; i++)
                        {
                            float sample = (position + i) % 24000 < 120 ? .6f : 0;
                            BitConverter.TryWriteBytes(bytes.AsSpan(i * 4, 4), sample);
                        }
                    if (length != bytes.Length) Array.Resize(ref bytes, length);
                    await queue!.Writer.WriteAsync(new(bytes, position, 0, 0, run), token);
                    position += length / format.BlockAlign;
                    await Task.Delay(TimeSpan.FromSeconds((double)(length / format.BlockAlign) / format.SampleRate), token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { failure = ex; }
            finally { queue!.Writer.TryComplete(); }
        }
    }

    private async Task ConsumeAsync(SignalSource source, string? endpointId, bool record, long run)
    {
        WaveFileWriter? writer = null;
        StreamWriter? packets = null;
        try
        {
            if (record)
            {
                Directory.CreateDirectory(Folder!);
                writer = new WaveFileWriter(Path.Combine(Folder!, "capture.wav"), format!);
                packets = new StreamWriter(Path.Combine(Folder!, "packets.csv"));
                await packets.WriteLineAsync("devicePosition,qpc100ns,flags,frames,generation");
            }
            await foreach (var packet in queue!.Reader.ReadAllAsync())
            {
                if (packet.Generation != run) continue;
                var analysis = AudioSamples.Analyze(packet.Data, CaptureFormat.GetEncoding(format!), format!.Channels, selectedChannel);
                frames += packet.Data.Length / format.BlockAlign;
                Latest = new(analysis, frames, Interlocked.Read(ref dropped), format.ToString());
                if (writer is not null && frames <= format.SampleRate * 180L)
                {
                    writer.Write(packet.Data, 0, packet.Data.Length);
                    await packets!.WriteLineAsync(FormattableString.Invariant($"{packet.DevicePosition},{packet.QpcPosition},{packet.Flags},{packet.Data.Length / format.BlockAlign},{run}"));
                }
            }
        }
        catch (Exception ex) { failure = ex; cancellation?.Cancel(); }
        finally
        {
            writer?.Dispose();
            if (packets is not null) await packets.DisposeAsync();
            if (record && Directory.Exists(Folder))
            {
                var metadata = new { SchemaVersion = 1, Source = source.ToString(), EndpointId = endpointId,
                    Format = format!.ToString(), format.SampleRate, format.Channels, format.BitsPerSample,
                    SelectedChannel = selectedChannel, Generation = run, FramesProcessed = frames,
                    DroppedBuffers = dropped, MaxRecordingSeconds = 180, RawRequested = false,
                    PlugPresence = "Unavailable", Error = failure?.Message, Utc = DateTime.UtcNow,
                    AppVersion = typeof(DiagnosticCapture).Assembly.GetName().Version?.ToString() };
                await File.WriteAllTextAsync(Path.Combine(Folder!, "capture.json"), JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }));
                await CaptureReport.WriteAsync(Folder!, source, Interlocked.Read(ref dropped));
            }
        }
    }

    public void Mark(string text)
    {
        markers.Add(new(Latest?.Frames ?? 0, DateTime.UtcNow, text));
    }

    public async Task StopAsync()
    {
        try
        {
            cancellation?.Cancel();
            if (recorder is not null)
            {
                recorder.StopRecording();
                await recorder.DisposeAsync();
                recorder = null;
            }
            if (producer is not null) await producer;
            queue?.Writer.TryComplete();
            if (consumer is not null) await consumer;
            if (Folder is not null && Directory.Exists(Folder))
            {
                await File.WriteAllTextAsync(Path.Combine(Folder, "markers.json"), JsonSerializer.Serialize(markers, new JsonSerializerOptions { WriteIndented = true }));
                var csv = new StringBuilder("frame,utc,text\r\n");
                foreach (var marker in markers)
                    csv.AppendLine(FormattableString.Invariant($"{marker.Frame},{marker.Utc:O},\"{marker.Text.Replace("\"", "\"\"")}\""));
                await File.WriteAllTextAsync(Path.Combine(Folder, "markers.csv"), csv.ToString());
            }
        }
        finally
        {
            device?.Dispose(); device = null;
            cancellation?.Dispose(); cancellation = null;
            producer = consumer = null;
        }
    }
}
