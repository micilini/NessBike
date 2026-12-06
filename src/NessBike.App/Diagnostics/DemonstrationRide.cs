using System.Diagnostics;
using NessBike.Core.Calibration;
using NessBike.Core.Sessions;
using NessBike.Core.Signals;

namespace NessBike.App.Diagnostics;

/// <summary>Opt-in artificial events for the dashboard preview; never calibrates or reads the bike.</summary>
public sealed class DemonstrationRide
{
    private readonly Stopwatch clock = new();
    private readonly WorkoutSession session = new(new BikeCalibrationProfile
    {
        Name = "Simulated ride", Evidence = "Simulated values for the dashboard preview only",
        MetresPerEvent = 3, KilocaloriesPerEvent = .02
    }, SignalSource.Simulation);
    private double nextEvent = .5;
    private long sequence;

    public TelemetrySnapshot Read()
    {
        double now = clock.Elapsed.TotalSeconds;
        while (nextEvent <= now)
        {
            double cyclePosition = nextEvent % 32;
            if (cyclePosition is < 20 or >= 26) session.Accept(new(nextEvent, ++sequence, session.Generation));
            nextEvent += cyclePosition switch { < 8 => .5, < 14 => 1.0 / 3, < 20 => 2.0 / 3, _ => .5 };
        }
        return session.Snapshot(now);
    }

    public void Toggle()
    {
        var snapshot = Read();
        double now = clock.Elapsed.TotalSeconds;
        if (snapshot.State == WorkoutState.Ready) { session.Start(now); clock.Start(); }
        else if (snapshot.State == WorkoutState.ManuallyPaused) session.Resume(now);
        else session.Pause(now);
    }

    public void Reset()
    {
        session.Reset(clock.Elapsed.TotalSeconds);
        clock.Stop();
        nextEvent = clock.Elapsed.TotalSeconds + .5;
    }
}
