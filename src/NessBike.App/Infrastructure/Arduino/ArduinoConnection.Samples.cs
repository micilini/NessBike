using System.Collections.Concurrent;
using System.IO;

namespace NessBike.App.Infrastructure.Arduino;

public sealed record ArduinoFrameBatch(ArduinoReading[] Frames, bool HasGap);

public sealed partial class ArduinoConnection
{
    private readonly object samplesGate = new();
    private readonly Queue<ArduinoReading> samples = new();
    private readonly ConcurrentQueue<BaselineRequest> baselineRequests = new();
    private bool sampleGap;

    /// <summary>Gets a counter boundary after a fresh PONG and its next SAMPLE; no firmware reset is needed.</summary>
    public Task<ArduinoReading> GetFreshBaselineAsync(CancellationToken cancellationToken = default)
    {
        if (!Latest.IsConnected) throw new InvalidOperationException("Connect the bike before starting.");
        var request = new BaselineRequest();
        baselineRequests.Enqueue(request);
        return request.Completion.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    }

    public ArduinoFrameBatch DrainSamples()
    {
        lock (samplesGate)
        {
            var batch = new ArduinoFrameBatch(samples.ToArray(), sampleGap);
            samples.Clear();
            sampleGap = false;
            return batch;
        }
    }

    private void EnqueueSample(ArduinoReading reading)
    {
        lock (samplesGate)
        {
            if (samples.Count >= 64) { samples.Clear(); sampleGap = true; }
            samples.Enqueue(reading);
        }
    }

    private void ResetSampleQueue()
    {
        lock (samplesGate) { samples.Clear(); sampleGap = false; }
        FailBaselineRequests(new IOException("New USB connection."));
    }

    private void FailBaselineRequests(Exception error)
    {
        while (baselineRequests.TryDequeue(out var request)) request.Completion.TrySetException(error);
    }

    private sealed class BaselineRequest
    {
        public string Nonce { get; } = Guid.NewGuid().ToString("N");
        public string ExpectedPong => "NB1,PONG," + Nonce;
        public bool PongReceived { get; set; }
        public TaskCompletionSource<ArduinoReading> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
