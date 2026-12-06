using System.IO;
using System.Text.Json;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;
using NessBike.Core.Sensors;
using NessBike.Core.Sessions;

namespace NessBike.App.Tests;

public sealed class WorkoutClosingTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "NessBike-close-test-" + Guid.NewGuid().ToString("N"));
    private static UsbSensorViewModel Sensor() => new(new ArduinoConnection(), () => [], (_, _) => Task.CompletedTask, TimeProvider.System);

    [Fact]
    public async Task CloseCanRetryTheSameWorkoutAfterAStorageFailure()
    {
        var store = new WorkoutStore(root);
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(store.SessionsDirectory, "blocks saving");
        var sensor = Sensor();
        var calibration = CalibrationStore.CreateDefault();
        var session = new SensorWorkoutSession(calibration.Profile);
        double start = UsbWorkoutRide.Now - 1;
        session.StartFromBaseline(new(1, 1000, 50, 1, 0), start);
        session.Observe(new(2, 1250, 51, 0, 1250000), start + .25);
        session.Observe(new(3, 1500, 52, 1, 1500000), start + .5);
        var ride = new UsbWorkoutRide(sensor, calibration, session, store);
        try
        {
            await Assert.ThrowsAnyAsync<IOException>(ride.CloseAsync);
            Assert.Null(ride.SavedPath);
            Assert.Equal(2, ride.Read().Events);
            File.Delete(store.SessionsDirectory);
            await ride.CloseAsync();
            await ride.CloseAsync();
            string path = Assert.Single(Directory.GetFiles(store.SessionsDirectory));
            Assert.Equal(path, ride.SavedPath);
            var saved = JsonSerializer.Deserialize<WorkoutRecord>(await File.ReadAllTextAsync(path))!;
            Assert.Equal(2, saved.Telemetry.Events);
            Assert.Equal(0.0072, saved.Telemetry.DistanceKm!.Value, 6);
            Assert.False(saved.Recovered);
        }
        finally { await sensor.CloseAsync(); }
    }

    [Fact]
    public async Task AnAutomaticCheckpointCanBeRecoveredAndResetRemovesItsRecoveryData()
    {
        var sensor = Sensor();
        var calibration = CalibrationStore.CreateDefault();
        var store = new WorkoutStore(root);
        var ride = new UsbWorkoutRide(sensor, calibration, new(calibration.Profile), store);
        double start = UsbWorkoutRide.Now - 1;
        try
        {
            ride.Observe(new(true, "TEST", new(1, 1000, 50, 1, 0), 50, null, null) { SampleReceivedAtSeconds = start });
            ride.Observe(new(true, "TEST", new(2, 1250, 51, 0, 1250000), 51, null, null) { SampleReceivedAtSeconds = start + .25 });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!Directory.Exists(store.PendingDirectory) || Directory.GetFiles(store.PendingDirectory, "*.json").Length == 0)
                await Task.Delay(10, timeout.Token);
            var pending = JsonSerializer.Deserialize<WorkoutRecord>(await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(store.PendingDirectory, "*.json"))))!;
            Assert.Equal(1, pending.Telemetry.Events);
            Assert.Equal(calibration, pending.Calibration);
            await ride.ResetAsync();
            Assert.Equal(new WorkoutRecoveryResult(0, 0), await store.RecoverAsync());
            Assert.Equal(0, ride.Read().Events);
            await ride.CloseAsync();
            Assert.False(Directory.Exists(store.SessionsDirectory));
        }
        finally { await sensor.CloseAsync(); }
    }

    [Fact]
    public async Task ClosingWaitsForAnInProgressCalibrationSaveAndSharesOneOperation()
    {
        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sensor = Sensor();
        var dashboard = new DashboardViewModel(null, sensor, CalibrationStore.CreateDefault(), saveCalibration: _ =>
        { entered.TrySetResult(); return saving.Task; });
        try
        {
            Task applying = dashboard.Calibration.SaveCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Task closing = dashboard.CloseAsync();
            Assert.Same(closing, dashboard.CloseAsync());
            Assert.True(dashboard.IsClosing && dashboard.IsPanelOpen);
            Assert.False(closing.IsCompleted);
            saving.SetResult();
            await Task.WhenAll(applying, closing).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(dashboard.HasClosingError);
        }
        finally { saving.TrySetResult(); await dashboard.CloseAsync(); }
    }

    [Fact]
    public async Task ClosingDoesNotWaitForAStalledConnectionAttemptToRecognizeTheBike()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var recognition = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sensor = new UsbSensorViewModel(new ArduinoConnection(), () => ["TEST"], (_, _) =>
        { entered.TrySetResult(); return recognition.Task; }, TimeProvider.System);
        var dashboard = new DashboardViewModel(null, sensor, CalibrationStore.CreateDefault());
        Task starting = dashboard.PrimaryActionCommand.ExecuteAsync(null);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(sensor.IsConnecting);
            await dashboard.CloseAsync().WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(starting.IsCompleted);
            Assert.False(dashboard.HasClosingError);
        }
        finally { recognition.TrySetResult(); await starting; await dashboard.CloseAsync(); }
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
