using NessBike.Core.Calibration;
using NessBike.Core.Sensors;
using NessBike.Core.Sessions;

namespace NessBike.Tests;

public sealed class SensorWorkoutSessionTests
{
    [Fact]
    public void AutomaticArmingStartsAtTheFirstNewPulseWithoutCountingOldMotion()
    {
        var ride = Create();
        var baseline = new SensorSample(40, 10000, 120, 1, 9500000);
        Assert.True(ride.TryArmFromBaseline(baseline, 20));
        Assert.Equal(WorkoutState.WaitingForMotion, ride.State);
        Assert.Equal(0, ride.Snapshot(20.1).Events);
        Assert.Equal(0, ride.Snapshot(20.1).ElapsedSeconds);
        Assert.False(ride.TryArmFromBaseline(baseline, 20.1));

        ride.Observe(new(41, 10250, 121, 0, 10100000), 20.25);
        var moving = ride.Snapshot(20.25);
        Assert.Equal(WorkoutState.Running, moving.State);
        Assert.Equal(1, moving.Events);
        Assert.Equal(.003, moving.DistanceKm);
        Assert.Equal(.15, moving.ElapsedSeconds, 8);
    }

    [Fact]
    public void AutomaticArmingRespectsManualPauseAndResetEstablishesANewBoundary()
    {
        var ride = Create();
        ride.TryArmFromBaseline(new(40, 10000, 120, 1, 9500000), 20);
        ride.Observe(new(41, 10250, 121, 0, 10100000), 20.25);
        ride.Pause(20.4);
        var pausedSample = new SensorSample(42, 10500, 123, 1, 10400000);
        Assert.False(ride.TryArmFromBaseline(pausedSample, 20.5));
        ride.Observe(pausedSample, 20.5);
        Assert.Equal(WorkoutState.ManuallyPaused, ride.State);
        Assert.Equal(1, ride.Snapshot(20.5).Events);

        var resetSample = new SensorSample(43, 10750, 124, 1, 10600000);
        ride.ResetFromBaseline(resetSample, 20.75);
        Assert.True(ride.TryArmFromBaseline(resetSample, 20.75));
        Assert.Equal(0, ride.Snapshot(20.75).Events);
        ride.Observe(new(44, 11000, 125, 0, 10900000), 21);
        Assert.Equal(1, ride.Snapshot(21).Events);
        ride.CaptureFailed(21.1);
        Assert.False(ride.TryArmFromBaseline(new(45, 11250, 126, 0, 11100000), 21.25));
        Assert.Equal(WorkoutState.CaptureUnavailable, ride.State);
    }

    [Fact]
    public void UsbDeliveryDelayCannotCreateAccelerationDuringSlowingRevolutions()
    {
        var ride = Create();
        ride.StartFromBaseline(new(1, 250, 0, 1, 0), 10.25);
        uint sequence = 1, count = 0, lastPulse = 0;
        double? previousSpeed = null;
        // Edges are acquired at 0.4, 0.9, 1.6, 2.5 and 3.6 seconds.
        // Reports arrive up to 200 ms later; the UI keeps ticking meanwhile.
        uint[] edges = [400000, 900000, 1600000, 2500000, 3600000];
        int nextEdge = 0;
        for (uint uptime = 500; uptime <= 4500; uptime += 250)
        {
            while (nextEdge < edges.Length && edges[nextEdge] <= uptime * 1000)
            {
                lastPulse = edges[nextEdge++];
                count++;
            }
            double receivedAt = 10 + uptime / 1000.0 + .2;
            CheckSpeed(ride.Snapshot(receivedAt - .001));
            ride.Observe(new(++sequence, uptime, count, 1, lastPulse), receivedAt);
            CheckSpeed(ride.Snapshot(receivedAt));
        }
        Assert.Equal(5, ride.Snapshot(14.7).Events);

        void CheckSpeed(TelemetrySnapshot snapshot)
        {
            if (snapshot.SpeedKmh is not > 0) return;
            if (previousSpeed is { } prior) Assert.True(snapshot.SpeedKmh <= prior + .00000001,
                $"Delayed USB report raised speed from {prior} to {snapshot.SpeedKmh}.");
            previousSpeed = snapshot.SpeedKmh;
        }
    }

    [Fact]
    public void FourMicrosecondPeriodsSurviveUsbJitterAndTheDeviceClockWrap()
    {
        var ride = Create();
        ride.StartFromBaseline(new(1, 4294500, 0, 1, 0), 20);
        ride.Observe(new(2, 4294750, 1, 0, 4294700000), 20.35);
        ride.Observe(new(3, 4295000, 1, 1, 4294700000), 20.52);
        // 500004 us later, the 32-bit microsecond clock has wrapped.
        ride.Observe(new(4, 4295250, 2, 0, 232708), 20.95);
        var result = ride.Snapshot(20.95);
        Assert.Equal(10.8 / .500004, result.SpeedKmh!.Value, 8);
        Assert.Equal(2, result.Events);
        Assert.False(result.HasGaps);
    }

    [Fact]
    public void ResumeFromDeviceBoundaryCannotCountMotionDuringManualPause()
    {
        var ride = Create();
        ride.StartFromBaseline(new(1, 250, 0, 1, 0), 10.25);
        ride.Observe(new(2, 500, 1, 0, 400000), 10.5);
        ride.Pause(10.6);
        ride.Observe(new(3, 750, 2, 1, 700000), 10.75);
        ride.ResumeFromBaseline(new(4, 1000, 3, 1, 900000), 11);
        ride.Observe(new(3, 750, 2, 1, 700000), 10.75);
        ride.Observe(new(5, 1250, 4, 0, 1200000), 11.25);
        var result = ride.Snapshot(11.25);
        Assert.Equal(2, result.Events);
        Assert.Equal(.006, result.DistanceKm);
        Assert.Null(result.SpeedKmh);
    }

    [Fact]
    public void SynchronizedBaselineExcludesOldFramesAndPreservesPostBoundaryBatches()
    {
        var ride = Create();
        ride.StartFromBaseline(new(4, 1000, 6, 1, 900000), 11);
        ride.Observe(new(3, 750, 4, 1, 700000), 10.75);
        ride.Observe(new(5, 1250, 8, 0, 1200000), 11.25);
        Assert.Equal(2, ride.Snapshot(11.25).Events);
        Assert.Null(ride.Snapshot(11.25).SpeedKmh);
        ride.Observe(new(6, 1500, 9, 0, 1400000), 11.5);
        Assert.Equal(3, ride.Snapshot(11.5).Events);
        Assert.Equal(54, ride.Snapshot(11.5).SpeedKmh!.Value, 6);
    }

    private static SensorWorkoutSession Create() => new(new BikeCalibrationProfile
    { MetresPerEvent = 3, KilocaloriesPerEvent = .02, EventsPerCrankRevolution = 1, CrankMotionConfirmed = true });

    [Fact]
    public void DevicePulseTimesDriveMetricsAndStopWithoutAddingDistance()
    {
        var ride = Create();
        ride.Observe(new(1, 250, 0, 1, 0), 10.25);
        ride.Start(10.3);
        ride.Observe(new(2, 500, 1, 0, 400000), 10.5);
        ride.Observe(new(3, 750, 1, 1, 400000), 10.75);
        ride.Observe(new(4, 1000, 2, 0, 900000), 11);
        var moving = ride.Snapshot(11);
        Assert.Equal(2, moving.Events);
        Assert.Equal(21.6, moving.SpeedKmh!.Value, 6);
        Assert.Equal(120, moving.CadenceRpm!.Value, 6);
        // Silence on the wire is not evidence that the sensor stopped.
        // Keep receiving unchanged counters to establish observed inactivity.
        uint sequence = 4;
        for (uint uptime = 1250; uptime <= 10000; uptime += 250)
            ride.Observe(new(++sequence, uptime, 2, 1, 900000), 10 + uptime / 1000.0);
        var stopped = ride.Snapshot(20);
        Assert.Equal(WorkoutState.AutoPaused, stopped.State);
        Assert.Equal(.006, stopped.DistanceKm);
        Assert.Equal(.04, stopped.EstimatedKilocalories);
        Assert.Equal(8.5, stopped.ElapsedSeconds, 6);
    }

    [Fact]
    public void MultiPulseReportsPreserveCountsUsingAMeanPeriod()
    {
        var ride = Create();
        ride.Observe(new(1, 250, 0, 1, 0), 10.25);
        ride.Start(10.3);
        ride.Observe(new(2, 500, 1, 0, 400000), 10.5);
        ride.Observe(new(3, 750, 3, 0, 700000), 10.75);
        var result = ride.Snapshot(10.75);
        Assert.Equal(3, result.Events);
        Assert.Equal(.009, result.DistanceKm);
        Assert.Equal(72, result.SpeedKmh!.Value, 6);
    }

    [Fact]
    public void FirstBatchAcrossStartBoundaryCannotIncludeUnknownOldPulses()
    {
        var ride = Create();
        ride.Observe(new(1, 250, 0, 1, 0), 10.25);
        ride.Start(10.3);
        ride.Observe(new(2, 500, 2, 0, 400000), 10.5);
        var result = ride.Snapshot(10.5);
        Assert.Equal(WorkoutState.CaptureUnavailable, result.State);
        Assert.True(result.HasGaps);
        Assert.Equal(0, result.Events);
    }

    [Fact]
    public void PulsesAcquiredBeforeStartAreRejectedEvenWhenReceivedLater()
    {
        var ride = Create();
        ride.Observe(new(1, 250, 0, 1, 0), 10.25);
        ride.Start(10.45);
        ride.Observe(new(2, 500, 1, 0, 400000), 10.5);
        Assert.Equal(0, ride.Snapshot(10.6).Events);
    }

    [Fact]
    public void ReconnectDoesNotCountExistingDeviceTotalsOrResumeAutomatically()
    {
        var ride = Create();
        ride.Observe(new(1, 250, 0, 1, 0), 10.25);
        ride.Start(10.3);
        ride.Observe(new(2, 500, 1, 0, 400000), 10.5);
        ride.CaptureFailed(10.6);
        ride.Observe(new(10, 2500, 80, 1, 2400000), 20.5);
        ride.Observe(new(11, 2750, 81, 1, 2700000), 20.75);
        Assert.Equal(1, ride.Snapshot(20.8).Events);
        ride.Resume(20.8);
        ride.Observe(new(12, 3000, 82, 0, 2900000), 21);
        Assert.Equal(2, ride.Snapshot(21).Events);
    }

    [Fact]
    public void MillisecondBoundaryCannotPutThePulseInTheFuture()
    {
        var ride = Create();
        ride.Observe(new(1, 250, 0, 1, 0), 10.25);
        ride.Start(10.3);
        ride.Observe(new(2, 500, 1, 0, 500200), 10.5);
        Assert.Equal(1, ride.Snapshot(10.5).Events);
        Assert.Equal(0, ride.Snapshot(10.5).ElapsedSeconds);
    }
}
