using System.IO;
using System.Text.Json;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;

namespace NessBike.App.Diagnostics;

/// <summary>Provides isolated fixtures for external process-kill and subsequent recovery checks.</summary>
public static class InterruptedWorkoutVerification
{
    public static async Task WaitForForcedTerminationAsync(string output)
    {
        Directory.CreateDirectory(output);
        var store = new WorkoutStore(Path.Combine(output, "workout-data"));
        if (Directory.Exists(store.PendingDirectory)) throw new InvalidOperationException("Use a fresh fixture directory.");
        var calibration = CalibrationStore.CreateDefault();
        var sensor = new UsbSensorViewModel(new ArduinoConnection(), () => [], (_, _) => Task.CompletedTask, TimeProvider.System);
        var ride = new UsbWorkoutRide(sensor, calibration, new(calibration.Profile), store);
        double start = UsbWorkoutRide.Now;
        ride.Observe(new(true, "FIXTURE", new(1, 1000, 50, 1, 0), 50, null, null) { SampleReceivedAtSeconds = start });
        for (uint pulse = 1; pulse <= 5; pulse++)
        {
            await Task.Delay(300);
            uint milliseconds = (uint)((UsbWorkoutRide.Now - start) * 1000);
            ride.Observe(new(true, "FIXTURE", new(pulse + 1, 1000 + milliseconds, 50 + pulse, 0, (1000 + milliseconds) * 1000),
                50 + pulse, null, null) { SampleReceivedAtSeconds = UsbWorkoutRide.Now });
        }
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        WorkoutRecord? checkpoint = null;
        while (checkpoint?.Telemetry.Events != 5)
        {
            await Task.Delay(20, deadline.Token);
            string? path = Directory.Exists(store.PendingDirectory) ? Directory.GetFiles(store.PendingDirectory, "*.json").SingleOrDefault() : null;
            if (path is not null) checkpoint = JsonSerializer.Deserialize<WorkoutRecord>(await File.ReadAllTextAsync(path, deadline.Token));
        }
        await File.WriteAllTextAsync(Path.Combine(output, "fixture-ready.json"), JsonSerializer.Serialize(new
        { ProcessId = Environment.ProcessId, Checkpoint = checkpoint, HardwareOpened = false }));
        await Task.Delay(Timeout.InfiniteTimeSpan); // The external verifier deliberately terminates this process.
    }

    public static async Task RecoverAsync(string output)
    {
        var store = new WorkoutStore(Path.Combine(output, "workout-data"));
        var result = await store.RecoverAsync();
        if (result != new WorkoutRecoveryResult(1, 0)) throw new InvalidOperationException("The interrupted workout was not recovered.");
        string saved = Directory.GetFiles(store.SessionsDirectory, "*.json").Single();
        var recovered = JsonSerializer.Deserialize<WorkoutRecord>(await File.ReadAllTextAsync(saved))!;
        if (!recovered.Recovered || !recovered.Telemetry.HasGaps || recovered.Telemetry.Events != 5 ||
            Math.Abs(recovered.Telemetry.DistanceKm!.Value - 0.018) > .000001)
            throw new InvalidOperationException("Recovery did not preserve the last checkpoint and mark the acquisition gap.");
        if (await store.RecoverAsync() != new WorkoutRecoveryResult(0, 0) || Directory.GetFiles(store.SessionsDirectory).Length != 1)
            throw new InvalidOperationException("Recovery duplicated an already recovered workout.");
        var sensor = new UsbSensorViewModel(new ArduinoConnection(), () => [], (_, _) => Task.CompletedTask, TimeProvider.System);
        var dashboard = new DashboardViewModel(null, sensor, CalibrationStore.CreateDefault(), recoveryMessage: result.Message);
        var window = new MainWindow(dashboard);
        window.Show();
        try
        {
            await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "recovery.png"));
            if (!dashboard.HasRecoveryMessage) throw new InvalidOperationException("The recovery notice was not shown.");
            dashboard.DismissRecoveryCommand.Execute(null);
            if (dashboard.HasRecoveryMessage) throw new InvalidOperationException("The recovery notice could not be dismissed.");
            await File.WriteAllTextAsync(Path.Combine(output, "recovery-verification.json"), JsonSerializer.Serialize(new
            {
                Status = "PASS_FORCED_TERMINATION_RECOVERY", LastCheckpointPreserved = true, Events = recovered.Telemetry.Events,
                CalibrationPreserved = recovered.Calibration == CalibrationStore.CreateDefault(), RecoveryNotice = true,
                NoDuplicates = true, HardwareOpened = false, Utc = DateTime.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { await dashboard.CloseAsync(); window.Close(); }
    }
}
