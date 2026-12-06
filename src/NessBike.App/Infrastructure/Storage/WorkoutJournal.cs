using System.IO;
using NessBike.Core.Sessions;

namespace NessBike.App.Infrastructure.Storage;

/// <summary>Checkpoints one workout at most once per second and serializes its final save or discard.</summary>
public sealed class WorkoutJournal
{
    private readonly WorkoutStore store;
    private readonly string sessionId = WorkoutStore.NewSessionId();
    private Task writing = Task.CompletedTask;
    private Task<string>? finishing;
    private double lastCheckpoint = double.NegativeInfinity;
    private bool sealedForChanges;
    private string? checkpointError;
    public string? Error => Volatile.Read(ref checkpointError);
    public WorkoutJournal(WorkoutStore store) => this.store = store;

    public void Checkpoint(StoredBikeCalibration calibration, TelemetrySnapshot snapshot, DateTimeOffset? startedAt, double now)
    {
        if (sealedForChanges || snapshot.Events == 0 || !writing.IsCompleted || now - lastCheckpoint < 1) return;
        lastCheckpoint = now;
        writing = WriteCheckpointAsync(Record(calibration, snapshot, startedAt));
    }

    public Task<string> FinishAsync(StoredBikeCalibration calibration, TelemetrySnapshot snapshot, DateTimeOffset? startedAt)
    {
        sealedForChanges = true;
        if (finishing is null || finishing.IsFaulted || finishing.IsCanceled)
            finishing = FinishCoreAsync(Record(calibration, snapshot, startedAt));
        return finishing;
    }

    public async Task DiscardAsync()
    {
        sealedForChanges = true;
        await writing.ConfigureAwait(false);
        await store.DiscardCheckpointAsync(sessionId).ConfigureAwait(false);
    }

    private async Task<string> FinishCoreAsync(WorkoutRecord record)
    {
        await writing.ConfigureAwait(false);
        return await store.SaveFinalAsync(record).ConfigureAwait(false);
    }

    private async Task WriteCheckpointAsync(WorkoutRecord record)
    {
        try
        {
            await store.SaveCheckpointAsync(record).ConfigureAwait(false);
            Volatile.Write(ref checkpointError, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Volatile.Write(ref checkpointError, "Automatic save is unavailable. Finish and save the workout before closing."); }
    }

    private WorkoutRecord Record(StoredBikeCalibration calibration, TelemetrySnapshot snapshot, DateTimeOffset? startedAt) =>
        new(sessionId, startedAt, DateTimeOffset.UtcNow, "USB_SERIAL", calibration, snapshot);
}
