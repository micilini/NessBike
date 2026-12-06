using System.Diagnostics;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Text.Json;
using NessBike.Core.Sensors;

namespace NessBike.App.Infrastructure.Arduino;

/// <summary>An immutable cross-thread snapshot; counts are pulses, never calibrated turns.</summary>
public sealed record ArduinoReading(bool IsConnected, string? Port, SensorSample? Sample,
    long Pulses, string? Error, string? EvidenceDirectory)
{
    public SensorContactTiming? Contact { get; init; }
    public double SampleReceivedAtSeconds { get; init; }
}

/// <summary>Owns one serial worker. Discovery requires our firmware's fresh PING, INFO and ordered samples.</summary>
public sealed partial class ArduinoConnection
{
    private ArduinoReading latest = new(false, null, null, 0, null, null);
    private CancellationTokenSource? cancellation;
    private Task worker = Task.CompletedTask;
    private readonly ConcurrentQueue<CounterResetMark> actions = new();
    public ArduinoReading Latest => Volatile.Read(ref latest);

    public async Task ConnectAsync(string[] candidates, string? evidenceRoot = null)
    {
        await DisconnectAsync();
        actions.Clear();
        ResetSampleQueue();
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var recognized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string folder = evidenceRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NessBike", "usb-captures", DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ") + "-" + Guid.NewGuid().ToString("N")[..8]);
        Volatile.Write(ref latest, new(false, null, null, 0, null, folder));
        worker = Task.Run(() => Run(candidates, folder, recognized, token));
        await recognized.Task;
    }

    public async Task DisconnectAsync()
    {
        cancellation?.Cancel();
        await worker;
        cancellation?.Dispose();
        cancellation = null;
    }

    /// <summary>Queues the exact received baseline so physical trials can distinguish counter resets from motion.</summary>
    public void RecordCounterReset(long baseline)
    {
        var reading = Latest;
        if (reading.IsConnected)
            actions.Enqueue(new(DateTime.UtcNow, "CounterReset", baseline, reading.Sample));
    }

    private sealed record CounterResetMark(DateTime Utc, string Action,
        long BaselineReceivedPulses, SensorSample? BoardSample, double? CommandSeconds = null);

    public void RecordWorkoutAction(string action, double commandSeconds)
    {
        var reading = Latest;
        if (reading.IsConnected)
            actions.Enqueue(new(DateTime.UtcNow, action, reading.Pulses, reading.Sample, commandSeconds));
    }

    private void Run(string[] candidates, string folder, TaskCompletionSource recognized, CancellationToken token)
    {
        string? failure = null;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (string portName in candidates)
            {
                token.ThrowIfCancellationRequested();
                try { ReadPort(portName, folder, recognized, token); return; }
                catch (Exception ex) when (IsConnectionFailure(ex))
                {
                    failure = ex.Message;
                    if (recognized.Task.IsCompletedSuccessfully) throw;
                }
            }
            throw new IOException(failure is null ? "NessBike Arduino not found. Check the USB cable." :
                "Could not identify the NessBike firmware. " + failure);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { recognized.TrySetCanceled(token); }
        catch (Exception ex) when (IsConnectionFailure(ex))
        {
            failure = ex.Message;
            recognized.TrySetException(ex);
        }
        finally
        {
            Volatile.Write(ref latest, Latest with { IsConnected = false, Error = token.IsCancellationRequested ? null : failure });
            try
            {
                if (Directory.Exists(folder))
                    File.WriteAllText(Path.Combine(folder, "connection.json"), JsonSerializer.Serialize(new
                    {
                        Source = "USB_SERIAL", Candidates = candidates,
                        FirmwareRecognized = recognized.Task.IsCompletedSuccessfully,
                        Reading = Latest, EndedUtc = DateTime.UtcNow, MetricCalibration = "WORKOUT_PROFILE"
                    }, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Volatile.Write(ref latest, Latest with { Error = "Could not save the USB summary: " + ex.Message }); }
        }
    }

    private void ReadPort(string portName, string folder, TaskCompletionSource recognized, CancellationToken token)
    {
        var protocol = new SensorProtocol(Guid.NewGuid());
        using var serial = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One)
        { NewLine = "\n", ReadTimeout = 100, WriteTimeout = 1000, DtrEnable = true, RtsEnable = false };
        using var log = new StreamWriter(Path.Combine(folder, portName + "-serial.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
        using var actionLog = new StreamWriter(Path.Combine(folder, portName + "-actions.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
        BaselineRequest? pendingBaseline = null;
        serial.Open();
        try
        {
            if (token.WaitHandle.WaitOne(1800)) token.ThrowIfCancellationRequested();
            serial.DiscardInBuffer();
            serial.WriteLine(protocol.PingCommand);
            serial.WriteLine("INFO");
            var watch = Stopwatch.StartNew();
            var line = new StringBuilder(96);
            double lastSampleMs = 0;
            double sampleReceivedAt = 0, baselineStartedMs = 0;
            while (true)
            {
                while (actions.TryDequeue(out var action)) actionLog.WriteLine(JsonSerializer.Serialize(action));
                token.ThrowIfCancellationRequested();
                if (protocol.IsRecognized && pendingBaseline is null && baselineRequests.TryDequeue(out pendingBaseline))
                {
                    serial.WriteLine("PING " + pendingBaseline.Nonce);
                    baselineStartedMs = watch.Elapsed.TotalMilliseconds;
                }
                if (pendingBaseline is not null && watch.Elapsed.TotalMilliseconds - baselineStartedMs > 3000)
                    throw new TimeoutException("The bike did not confirm the reading request.");
                if (!protocol.IsRecognized && watch.Elapsed.TotalSeconds > 5)
                    throw new TimeoutException("The device did not respond with the expected identity.");
                if (watch.Elapsed.TotalMilliseconds - lastSampleMs > 3000)
                    throw new TimeoutException("The bike stopped sending USB data. Reconnect to continue.");
                int value;
                try { value = serial.ReadByte(); }
                catch (TimeoutException) { continue; }
                if (value == '\r') continue;
                if (value != '\n')
                {
                    if (value is < 32 or > 126 || line.Length >= 96) throw new InvalidDataException("Invalid serial message.");
                    line.Append((char)value);
                    continue;
                }
                string message = line.ToString();
                line.Clear();
                log.WriteLine(JsonSerializer.Serialize(new { Utc = DateTime.UtcNow, Source = "USB_SERIAL", Port = portName, Line = message }));
                if (pendingBaseline is not null && message == pendingBaseline.ExpectedPong)
                { pendingBaseline.PongReceived = true; continue; }
                bool wasRecognized = protocol.IsRecognized;
                var previous = protocol.Latest;
                protocol.Accept(message);
                bool sampleArrived = !ReferenceEquals(previous, protocol.Latest);
                if (sampleArrived)
                {
                    lastSampleMs = watch.Elapsed.TotalMilliseconds;
                    sampleReceivedAt = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                }
                if (!protocol.IsRecognized) continue;
                var reading = new ArduinoReading(true, portName, protocol.Latest, protocol.Pulses, null, folder)
                { Contact = protocol.Contact, SampleReceivedAtSeconds = sampleReceivedAt };
                Volatile.Write(ref latest, reading);
                if (sampleArrived || !wasRecognized) EnqueueSample(reading);
                recognized.TrySetResult();
                if (sampleArrived && pendingBaseline is { PongReceived: true })
                {
                    actionLog.WriteLine(JsonSerializer.Serialize(new CounterResetMark(DateTime.UtcNow,
                        "SynchronizeBaseline", reading.Pulses, reading.Sample, sampleReceivedAt)));
                    pendingBaseline.Completion.TrySetResult(reading);
                    pendingBaseline = null;
                }
            }
        }
        finally
        {
            var ended = new IOException("USB reading stopped.");
            pendingBaseline?.Completion.TrySetException(ended);
            FailBaselineRequests(ended);
            try { while (actions.TryDequeue(out var action)) actionLog.WriteLine(JsonSerializer.Serialize(action)); }
            finally { serial.Close(); }
        }
    }

    private static bool IsConnectionFailure(Exception error) => error is
        IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or TimeoutException or ArgumentException;
}
