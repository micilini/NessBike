using NessBike.Core.Calibration;
using NessBike.Core.Sessions;
using NessBike.Core.Signals;

namespace NessBike.Tests;

public class WorkoutSessionTests
{
    [Fact]
    public void AShorterMeasuredRevolutionStillIncreasesSpeed()
    {
        var session = Create();
        session.Start(0);
        session.Accept(new(1, 1, 0));
        session.Accept(new(2, 2, 0));
        double initial = session.Snapshot(2).SpeedKmh!.Value;
        session.Accept(new(2.5, 3, 0));
        var faster = session.Snapshot(2.5);
        Assert.Equal(initial * 2, faster.SpeedKmh!.Value, 8);
        Assert.Equal(3, faster.Events);
    }

    [Fact]
    public void SlowingRevolutionsDoNotMakeSpeedJumpUpWhenTheNextPulseArrives()
    {
        var session = Create();
        session.Start(0);
        session.Accept(new(1, 1, 0));
        session.Accept(new(2, 2, 0));
        long sequence = 2;
        double previousSpeed = session.Snapshot(2).SpeedKmh!.Value;
        foreach (double arrival in new[] { 3.5, 5.5, 8.0 })
        {
            double immediatelyBefore = session.Snapshot(arrival).SpeedKmh!.Value;
            Assert.True(session.Accept(new(arrival, ++sequence, 0)));
            double immediatelyAfter = session.Snapshot(arrival).SpeedKmh!.Value;
            Assert.Equal(immediatelyBefore, immediatelyAfter, 8);
            Assert.True(immediatelyAfter <= previousSpeed);
            previousSpeed = immediatelyAfter;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidBatchCannotAdvanceTheEventCursor(int count)
    {
        var session = Create();
        session.Start(0);
        Assert.False(session.Accept(new(.5, 1, 0, count)));
        Assert.True(session.Accept(new(.5, 1, 0)));
        Assert.Equal(1, session.Snapshot(.5).Events);
    }

    private static WorkoutSession Create() => new(new BikeCalibrationProfile
    {
        MetresPerEvent = 3, KilocaloriesPerEvent = .02, EventsPerCrankRevolution = 2,
        CrankMotionConfirmed = true, Evidence = "Synthetic test only"
    }, SignalSource.Simulation);

    private static void Continuous(WorkoutSession session)
    {
        session.Start(0);
        for (int t = 10; t <= 20; t++) Assert.True(session.Accept(new(t, t, session.Generation)));
    }

    [Fact]
    public void IndependentNumericalExampleMatchesAllMetrics()
    {
        var session = Create(); session.Start(0);
        for (int i = 1; i <= 100; i++) session.Accept(new(i * .5, i, 0));
        var snapshot = session.Snapshot(50);
        Assert.Equal(21.6, snapshot.SpeedKmh!.Value, 8);
        Assert.Equal(.3, snapshot.DistanceKm!.Value, 8);
        Assert.Equal(60, snapshot.CadenceRpm);
        Assert.Equal(2, snapshot.EstimatedKilocalories);
    }

    [Fact]
    public void LateTickClosesAtDeadlineAndResumptionExcludesPause()
    {
        var session = Create(); Continuous(session);
        var paused = session.Snapshot(26);
        Assert.Equal(13, paused.ElapsedSeconds);
        Assert.Equal(WorkoutState.AutoPaused, paused.State);
        session.Accept(new(50, 50, 0));
        var resumed = session.Snapshot(50);
        Assert.Equal(13, resumed.ElapsedSeconds);
        Assert.Null(resumed.SpeedKmh);
        Assert.Equal(14, session.Snapshot(51).ElapsedSeconds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactBoundaryIsIndependentOfTimerOrder(bool tickFirst)
    {
        var session = Create(); Continuous(session);
        if (tickFirst) session.Snapshot(23);
        session.Accept(new(23, 23, 0));
        var result = session.Snapshot(23);
        Assert.Equal(13, result.ElapsedSeconds);
        Assert.Null(result.SpeedKmh);
        Assert.Equal(12, result.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DelayedPauseOrEndCannotCountBeyondTolerance(bool manualPause)
    {
        var session = Create(); Continuous(session);
        if (manualPause) session.Pause(26); else session.End(26);
        Assert.Equal(13, session.Snapshot(40).ElapsedSeconds);
        Assert.False(session.Accept(new(41, 41, 0)));
    }

    [Fact]
    public void ManualPauseRejectsPulsesAndDelayedPulsesAfterResume()
    {
        var session = Create(); Continuous(session); session.Pause(21);
        Assert.False(session.Accept(new(22, 22, 0)));
        session.Resume(30);
        Assert.False(session.Accept(new(25, 25, 0)));
        Assert.False(session.Accept(new(30, 30, 0)));
        Assert.Equal(11, session.Snapshot(35).ElapsedSeconds);
        Assert.Equal(WorkoutState.WaitingForMotion, session.State);
        Assert.True(session.Accept(new(36, 36, 0)));
        Assert.Null(session.Snapshot(36).SpeedKmh);
    }

    [Fact]
    public void ResetRejectsPreviousGenerationAndRequiresNewStart()
    {
        var session = Create(); Continuous(session); session.Reset(22);
        Assert.False(session.Accept(new(23, 23, 0)));
        Assert.False(session.Accept(new(23, 23, 1)));
        session.Start(24);
        Assert.False(session.Accept(new(25, 25, 0)));
        Assert.False(session.Accept(new(24, 24, 1)));
        Assert.True(session.Accept(new(26, 26, 1)));
        var result = session.Snapshot(26);
        Assert.Equal(1, result.Events);
        Assert.Equal(.003, result.DistanceKm);
        Assert.Equal(0, result.ElapsedSeconds);
    }

    [Fact]
    public void SlowingReducesSpeedWhileNoEventsFreezeTotals()
    {
        var session = Create(); session.Start(0);
        session.Accept(new(1, 1, 0)); session.Accept(new(1.25, 2, 0));
        double fast = session.Snapshot(1.25).SpeedKmh!.Value;
        session.Accept(new(1.75, 3, 0));
        var slow = session.Snapshot(1.75);
        Assert.Equal(fast / 2, slow.SpeedKmh!.Value);
        Assert.True(session.Snapshot(2.5).SpeedKmh < slow.SpeedKmh);
        var stopped = session.Snapshot(10);
        Assert.Equal(slow.DistanceKm, stopped.DistanceKm);
        Assert.Equal(slow.EstimatedKilocalories, stopped.EstimatedKilocalories);
        Assert.Equal(0, stopped.SpeedKmh);
    }

    [Fact]
    public void DuplicatesOutOfOrderAndCaptureFailureDoNotInventData()
    {
        var session = Create(); Continuous(session);
        Assert.False(session.Accept(new(20, 99, 0)));
        Assert.False(session.Accept(new(19, 100, 0)));
        Assert.False(session.Accept(new(21, 20, 0)));
        session.CaptureFailed(21);
        Assert.Null(session.Snapshot(22).SpeedKmh);
        Assert.True(session.Snapshot(22).HasGaps);
        session.Resume(30);
        Assert.False(session.Accept(new(31, 31, 0)));
        session.Accept(new(31, 31, session.Generation));
        Assert.Null(session.Snapshot(31).SpeedKmh);
    }

    [Fact]
    public void MissingScalesRemainUnavailableAndResidualRotationHidesCadence()
    {
        var uncalibrated = new WorkoutSession(new(), SignalSource.RealCapture);
        uncalibrated.Start(0); uncalibrated.Accept(new(1, 1, 0)); uncalibrated.Accept(new(2, 2, 0));
        var result = uncalibrated.Snapshot(2);
        Assert.Null(result.SpeedKmh); Assert.Null(result.DistanceKm); Assert.Null(result.EstimatedKilocalories);
        Assert.Null(result.CadenceRpm);
        var residual = new WorkoutSession(new() { EventsPerCrankRevolution = 2 }, SignalSource.Replay);
        residual.Start(0); residual.Accept(new(1, 1, 0)); residual.Accept(new(2, 2, 0));
        Assert.Null(residual.Snapshot(2).CadenceRpm);
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    public void InvalidFactorsAreRejected(double factor) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSession(new() { MetresPerEvent = factor }, SignalSource.Simulation));

    [Fact]
    public void SeparateTrialsNormalizeDifferentNumbersOfTurns()
    {
        var profile = BikeCalibrationProfile.FromSeparateTrials(20, .12, 30, 60, .8, "Synthetic normalization test");
        Assert.Equal(3, profile.MetresPerEvent);
        Assert.Equal(.02, profile.KilocaloriesPerEvent);
        Assert.Equal(2, profile.EventsPerCrankRevolution);
        Assert.False(profile.CrankMotionConfirmed);
    }
}
