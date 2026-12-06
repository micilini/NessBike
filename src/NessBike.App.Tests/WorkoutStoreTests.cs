using System.IO;
using System.Text.Json;
using NessBike.App.Infrastructure.Storage;
using NessBike.Core.Sessions;
using NessBike.Core.Signals;

namespace NessBike.App.Tests;

public sealed class WorkoutStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "NessBike-workout-test-" + Guid.NewGuid().ToString("N"));
    private WorkoutStore Store => new(root);
    private static WorkoutRecord Record() => new(WorkoutStore.NewSessionId(), DateTimeOffset.UtcNow.AddMinutes(-5),
        DateTimeOffset.UtcNow, "USB_SERIAL", CalibrationStore.CreateDefault(),
        new(WorkoutState.Running, SignalSource.RealCapture, 1, 10, 300, 12, 0.036, 0.89, 60, 10, 15, false));

    [Fact]
    public async Task RecoveryPreservesTotalsAndCalibrationAndMarksAnInterruptedWorkout()
    {
        var original = Record();
        await Store.SaveCheckpointAsync(original);
        Assert.Equal(new WorkoutRecoveryResult(1, 0), await Store.RecoverAsync());
        var recovered = JsonSerializer.Deserialize<WorkoutRecord>(await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(Store.SessionsDirectory))))!;
        Assert.Equal(original.SessionId, recovered.SessionId);
        Assert.Equal(original.StartedAtUtc, recovered.StartedAtUtc);
        Assert.Equal(original.Calibration, recovered.Calibration);
        Assert.Equal(original.Telemetry.Events, recovered.Telemetry.Events);
        Assert.Equal(original.Telemetry.DistanceKm, recovered.Telemetry.DistanceKm);
        Assert.Equal(original.Telemetry.EstimatedKilocalories, recovered.Telemetry.EstimatedKilocalories);
        Assert.Equal(original.Telemetry.ElapsedSeconds, recovered.Telemetry.ElapsedSeconds);
        Assert.Equal(WorkoutState.Finished, recovered.Telemetry.State);
        Assert.Equal(0, recovered.Telemetry.SpeedKmh);
        Assert.True(recovered.Recovered && recovered.Telemetry.HasGaps);
        Assert.Empty(Directory.GetFiles(Store.PendingDirectory));
        Assert.Equal(new WorkoutRecoveryResult(0, 0), await Store.RecoverAsync());
    }

    [Fact]
    public async Task AnAlreadyFinalizedWorkoutIsNeverOverwrittenOrDuplicatedByRecovery()
    {
        var original = Record();
        await Store.SaveCheckpointAsync(original);
        string saved = await Store.SaveFinalAsync(original with { Telemetry = original.Telemetry with { State = WorkoutState.Finished, Events = 20 } });
        Assert.Empty(Directory.GetFiles(Store.PendingDirectory));
        byte[] bytes = await File.ReadAllBytesAsync(saved);
        await Store.SaveCheckpointAsync(original); // A process can die after final rename but before checkpoint removal.
        Assert.Equal(new WorkoutRecoveryResult(0, 0), await Store.RecoverAsync());
        Assert.Equal(bytes, await File.ReadAllBytesAsync(saved));
        Assert.Single(Directory.GetFiles(Store.SessionsDirectory));
    }

    [Fact]
    public async Task UnreadableCheckpointsAreKeptWhileValidWorkoutsStillRecover()
    {
        var good = Record();
        await Store.SaveCheckpointAsync(good);
        string invalid = Path.Combine(Store.PendingDirectory, "invalid.json");
        await File.WriteAllTextAsync(invalid, "{broken");
        await File.WriteAllTextAsync(Path.Combine(Store.PendingDirectory, "orphan.tmp"), "incomplete write");
        Assert.Equal(new WorkoutRecoveryResult(1, 1), await Store.RecoverAsync());
        Assert.Equal("{broken", await File.ReadAllTextAsync(invalid));
        Assert.Single(Directory.GetFiles(Store.SessionsDirectory));
        Assert.True(File.Exists(Path.Combine(Store.PendingDirectory, "orphan.tmp")));
    }

    [Fact]
    public async Task AFailedFinalSaveKeepsTheCheckpointForTheNextStartup()
    {
        var original = Record();
        await Store.SaveCheckpointAsync(original);
        await File.WriteAllTextAsync(Store.SessionsDirectory, "blocks session folder");
        await Assert.ThrowsAnyAsync<IOException>(() => Store.SaveFinalAsync(original));
        Assert.Single(Directory.GetFiles(Store.PendingDirectory, "*.json"));
        File.Delete(Store.SessionsDirectory);
        Assert.Equal(new WorkoutRecoveryResult(1, 0), await Store.RecoverAsync());
    }

    [Fact]
    public async Task InvalidReplacementCannotDestroyTheLastSuccessfulCheckpoint()
    {
        var original = Record();
        await Store.SaveCheckpointAsync(original);
        string path = Assert.Single(Directory.GetFiles(Store.PendingDirectory));
        byte[] bytes = await File.ReadAllBytesAsync(path);
        await Assert.ThrowsAsync<InvalidDataException>(() => Store.SaveCheckpointAsync(original with { Telemetry = original.Telemetry with { Events = -1 } }));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        Assert.Empty(Directory.GetFiles(Store.PendingDirectory, "*.tmp"));
    }

    [Fact]
    public async Task DiscardAndEmptyWorkoutsDoNotCreateRecoveredSessions()
    {
        await Store.DiscardCheckpointAsync(WorkoutStore.NewSessionId());
        var original = Record();
        await Store.SaveCheckpointAsync(original);
        await Store.DiscardCheckpointAsync(original.SessionId);
        await Store.SaveCheckpointAsync(Record() with { Telemetry = original.Telemetry with { Events = 0 } });
        Assert.Equal(new WorkoutRecoveryResult(0, 0), await Store.RecoverAsync());
        Assert.False(Directory.Exists(Store.SessionsDirectory));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
