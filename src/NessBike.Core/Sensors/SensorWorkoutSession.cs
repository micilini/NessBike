using NessBike.Core.Calibration;
using NessBike.Core.Sessions;
using NessBike.Core.Signals;

namespace NessBike.Core.Sensors;

/// <summary>Single-consumer bridge from cumulative sensor samples to a workout on the host's monotonic clock.</summary>
public sealed class SensorWorkoutSession
{
    private readonly WorkoutSession session;
    private SensorCounter counter = new();
    private SensorSample? previous;
    private double lastReceipt = double.NegativeInfinity;
    private double commandCut = double.NegativeInfinity;
    private double clockOrigin;
    private double deviceElapsedMs;
    private double synchronizedThrough = double.NegativeInfinity;
    private long eventSequence;

    public WorkoutState State => session.State;

    public SensorWorkoutSession(BikeCalibrationProfile profile, double autoPauseAfterSeconds = 8)
    {
        session = new(profile, SignalSource.RealCapture, autoPauseAfterSeconds);
    }

    /// <summary>Receipt timestamps and commands must use the same host monotonic seconds.</summary>
    public void Observe(SensorSample sample, double receivedAt)
    {
        if (!double.IsFinite(receivedAt) || receivedAt < 0)
            throw new ArgumentOutOfRangeException(nameof(receivedAt));
        if (receivedAt <= synchronizedThrough) return;
        if (receivedAt < lastReceipt) throw new ArgumentOutOfRangeException(nameof(receivedAt));
        uint increments = previous is null ? 0 : SensorCounter.Delta(sample.TotalPulses, previous.TotalPulses);
        double priorReceipt = lastReceipt;
        counter.Accept(sample);
        if (previous is null) { clockOrigin = receivedAt; deviceElapsedMs = 0; }
        else deviceElapsedMs += SensorCounter.Delta(sample.UptimeMs, previous.UptimeMs);
        previous = sample;
        lastReceipt = receivedAt;
        if (increments == 0) return;

        uint ageUs = unchecked(sample.UptimeMs * 1000 - sample.LastPulseUs);
        // millis() quantization and the snapshot can put the edge just after
        // the reported millisecond. Bound this to the receipt, never the future.
        if (ageUs > uint.MaxValue - 10000) ageUs = 0;
        if (ageUs > 2000000) { CaptureFailed(receivedAt); return; }
        double timestamp = Math.Min(receivedAt, clockOrigin + deviceElapsedMs / 1000 - ageUs / 1_000_000.0);
        eventSequence = checked(eventSequence + increments);
        if (timestamp <= commandCut) return;
        if (session.State is not (WorkoutState.WaitingForMotion or WorkoutState.Running or WorkoutState.AutoPaused)) return;
        // A multi-event packet crossing a command boundary has unknown earlier
        // timestamps. Freeze rather than assigning old motion to a new workout.
        if (increments > 1 && priorReceipt < commandCut) { CaptureFailed(receivedAt); return; }
        session.Accept(new(timestamp, eventSequence, session.Generation, (int)increments));
    }

    // Serial delivery is delayed. An edge may already exist on the device
    // while its frame is in transit, so host time is not evidence of no pulse.
    public TelemetrySnapshot Snapshot(double now) => session.Snapshot(now,
        previous is null ? null : clockOrigin + deviceElapsedMs / 1000);

    public void Start(double now) { session.Start(now); commandCut = now; }
    public void Pause(double now) { session.Pause(now); commandCut = now; }
    public void Resume(double now) { session.Resume(now); commandCut = now; }
    public void End(double now) { session.End(now); commandCut = now; }
    public void Reset(double now) { session.Reset(now); commandCut = now; }

    /// <summary>A fresh PONG followed by this sample establishes a device-side counter boundary.</summary>
    public void StartFromBaseline(SensorSample sample, double receivedAt) { SetBaseline(sample, receivedAt); Start(receivedAt); }
    public void ResumeFromBaseline(SensorSample sample, double receivedAt) { SetBaseline(sample, receivedAt); Resume(receivedAt); }
    public void ResetFromBaseline(SensorSample sample, double receivedAt) { SetBaseline(sample, receivedAt); Reset(receivedAt); }

    /// <summary>Arms a ready workout from a recognized device sample; the first new pulse starts its clock.</summary>
    public bool TryArmFromBaseline(SensorSample sample, double receivedAt)
    {
        if (State != WorkoutState.Ready) return false;
        StartFromBaseline(sample, receivedAt);
        return true;
    }

    private void SetBaseline(SensorSample sample, double receivedAt)
    {
        if (!double.IsFinite(receivedAt) || receivedAt < 0) throw new ArgumentOutOfRangeException(nameof(receivedAt));
        counter = new();
        counter.Accept(sample);
        previous = sample;
        clockOrigin = lastReceipt = synchronizedThrough = receivedAt;
        deviceElapsedMs = 0;
    }

    /// <summary>Ends the acquisition segment; reconnect establishes a fresh device baseline.</summary>
    public void CaptureFailed(double now)
    {
        if (session.State is not (WorkoutState.Ready or WorkoutState.Finished)) session.CaptureFailed(now);
        counter = new();
        previous = null;
        lastReceipt = double.NegativeInfinity;
        synchronizedThrough = double.NegativeInfinity;
        commandCut = now;
    }
}
