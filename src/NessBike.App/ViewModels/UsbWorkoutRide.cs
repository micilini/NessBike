using System.Diagnostics;
using System.IO;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using NessBike.Core.Sensors;
using NessBike.Core.Sessions;

namespace NessBike.App.ViewModels;

/// <summary>Serializes workout commands with a confirmed device counter boundary on the UI consumer.</summary>
public sealed class UsbWorkoutRide
{
    private readonly UsbSensorViewModel sensor;
    private readonly SensorWorkoutSession session;
    private DateTimeOffset? startedAt;
    private bool closed;
    private Task<string>? saving;
    public StoredBikeCalibration Calibration { get; }
    public bool IsBusy { get; private set; }
    public string? Error { get; private set; }
    public string? SavedPath { get; private set; }
    public WorkoutState State => session.State;
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public UsbWorkoutRide(UsbSensorViewModel sensor, StoredBikeCalibration calibration)
    {
        this.sensor = sensor;
        Calibration = calibration;
        session = new(calibration.Profile, calibration.AutoPauseAfterSeconds);
        sensor.SampleReceived += Observe;
        sensor.SamplesLost += CaptureLost;
        sensor.ConnectionLost += CaptureLost;
        if (sensor.Reading.IsConnected) Observe(sensor.Reading);
    }

    private void Observe(ArduinoReading reading)
    {
        if (closed || reading.Sample is null) return;
        try
        {
            if (session.TryArmFromBaseline(reading.Sample, reading.SampleReceivedAtSeconds))
            {
                ClearWorkoutMetadata();
                sensor.RecordWorkoutAction("ArmWorkout", reading.SampleReceivedAtSeconds);
                return;
            }
            session.Observe(reading.Sample, reading.SampleReceivedAtSeconds);
            if (State == WorkoutState.Running) startedAt ??= DateTimeOffset.UtcNow;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        { CaptureLost(); }
    }

    private void CaptureLost()
    {
        if (closed) return;
        session.CaptureFailed(Now);
        if (State == WorkoutState.CaptureUnavailable) Error = "Reading interrupted · reconnect and resume your workout";
    }

    public TelemetrySnapshot Read() => session.Snapshot(Now);

    public Task ToggleAsync() => AtFreshBoundaryAsync(reading =>
    {
        var sample = reading.Sample!;
        double now = reading.SampleReceivedAtSeconds;
        switch (State)
        {
            case WorkoutState.Ready:
                session.TryArmFromBaseline(sample, now);
                ClearWorkoutMetadata();
                sensor.RecordWorkoutAction("ArmWorkout", now);
                break;
            case WorkoutState.Finished:
                session.ResetFromBaseline(sample, now);
                session.TryArmFromBaseline(sample, now);
                ClearWorkoutMetadata();
                sensor.RecordWorkoutAction("ArmWorkout", now);
                break;
            case WorkoutState.ManuallyPaused:
            case WorkoutState.CaptureUnavailable:
                session.ResumeFromBaseline(sample, now);
                sensor.RecordWorkoutAction("ResumeWorkout", now);
                break;
            default:
                session.Pause(now);
                sensor.RecordWorkoutAction("PauseWorkout", now);
                break;
        }
    });

    public async Task ResetAsync()
    {
        if (IsBusy || closed) return;
        if (sensor.IsConnected)
            await AtFreshBoundaryAsync(reading =>
            {
                session.ResetFromBaseline(reading.Sample!, reading.SampleReceivedAtSeconds);
                ClearWorkoutMetadata();
                session.TryArmFromBaseline(reading.Sample!, reading.SampleReceivedAtSeconds);
                sensor.RecordWorkoutAction("ResetWorkout", reading.SampleReceivedAtSeconds);
            });
        else
        {
            session.Reset(Now);
            ClearWorkoutMetadata();
        }
    }

    private void ClearWorkoutMetadata()
    {
        startedAt = null;
        SavedPath = null;
        saving = null;
        Error = null;
    }

    public async Task FinishAsync()
    {
        if (IsBusy || State == WorkoutState.Ready || SavedPath is not null) return;
        if (sensor.IsConnected && State != WorkoutState.Finished)
            await AtFreshBoundaryAsync(reading => session.End(reading.SampleReceivedAtSeconds));
        else session.End(Now);
        if (State != WorkoutState.Finished) return;
        IsBusy = true;
        try
        {
            saving = CalibrationStore.SaveWorkoutAsync(Calibration, Read(), startedAt);
            SavedPath = await saving;
            sensor.RecordWorkoutAction("FinishWorkout", Now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { saving = null; Error = "Could not save the workout. Try finishing it again."; }
        finally { IsBusy = false; }
    }

    private async Task AtFreshBoundaryAsync(Action<ArduinoReading> command)
    {
        if (IsBusy || closed) return;
        IsBusy = true;
        Error = null;
        sensor.Refresh();
        sensor.SuspendSampleDelivery();
        try
        {
            var baseline = await sensor.GetFreshBaselineAsync();
            if (closed) return;
            var batch = sensor.TakePendingSamples();
            if (batch.HasGap) session.CaptureFailed(baseline.SampleReceivedAtSeconds);
            foreach (var frame in batch.Frames.Where(frame => frame.SampleReceivedAtSeconds <= baseline.SampleReceivedAtSeconds)) Observe(frame);
            command(baseline);
            foreach (var frame in batch.Frames.Where(frame => frame.SampleReceivedAtSeconds > baseline.SampleReceivedAtSeconds)) Observe(frame);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or OperationCanceledException)
        { if (!closed) { session.CaptureFailed(Now); Error = "The bike did not confirm the command. Check USB and resume."; } }
        finally { sensor.ResumeSampleDelivery(); IsBusy = false; }
    }

    public async Task CloseAsync()
    {
        if (closed) return;
        sensor.Refresh();
        closed = true;
        sensor.SampleReceived -= Observe;
        sensor.SamplesLost -= CaptureLost;
        sensor.ConnectionLost -= CaptureLost;
        if (State is not (WorkoutState.Ready or WorkoutState.Finished)) session.End(Now);
        if (State == WorkoutState.Finished && SavedPath is null && Read().Events > 0)
        {
            try { SavedPath = await (saving ??= CalibrationStore.SaveWorkoutAsync(Calibration, Read(), startedAt)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error = ex.Message; }
        }
    }
}
