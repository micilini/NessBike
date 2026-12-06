using System.IO;
using System.Text.Json;
using NessBike.App.Infrastructure.Storage;
using NessBike.Core.Sensors;

namespace NessBike.App.Tests;

public sealed class CalibrationStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "NessBike-calibration-test-" + Guid.NewGuid().ToString("N"));
    private string ProfilePath => Path.Combine(directory, "calibration.json");

    [Fact]
    public async Task FirstUseInstallsTheTestedBikeReference()
    {
        Assert.False(File.Exists(ProfilePath));
        var profile = await CalibrationStore.LoadAsync(ProfilePath);
        Assert.True(File.Exists(ProfilePath));
        Assert.True(profile.IsDefault);
        Assert.Equal(3.6, profile.Profile.MetresPerEvent);
        Assert.Equal(0.089, profile.Profile.KilocaloriesPerEvent);
        Assert.Equal(1, profile.Profile.EventsPerCrankRevolution);
        Assert.True(profile.Profile.CrankMotionConfirmed);
        Assert.Equal(8, profile.AutoPauseAfterSeconds);
        Assert.Equal(SensorProtocol.SignalDefinition, profile.SignalDefinition);
    }

    [Fact]
    public async Task DefaultMetricsAdvanceOnlyFromNewRealSensorPulses()
    {
        var profile = await CalibrationStore.LoadAsync(ProfilePath);
        var workout = new SensorWorkoutSession(profile.Profile, profile.AutoPauseAfterSeconds);
        workout.TryArmFromBaseline(new(1, 1000, 50, 1, 0), 10);
        Assert.Equal(0, workout.Snapshot(10).Events);
        workout.Observe(new(2, 1250, 51, 0, 1250000), 10.25);
        workout.Observe(new(3, 1500, 52, 1, 1500000), 10.5);
        var snapshot = workout.Snapshot(10.5);
        Assert.Equal(2, snapshot.Events);
        Assert.Equal(0.0072, snapshot.DistanceKm!.Value, 6);
        Assert.Equal(0.178, snapshot.EstimatedKilocalories!.Value, 6);
        Assert.True(snapshot.SpeedKmh > 0);
    }

    [Fact]
    public async Task LoadingAnExistingCustomProfilePreservesItsBytes()
    {
        var custom = CalibrationStore.CreateDefault() with
        {
            Profile = CalibrationStore.CreateDefault().Profile with { Name = "Custom bike", MetresPerEvent = 4.2 },
            IsDefault = false
        };
        await CalibrationStore.SaveAsync(custom, ProfilePath);
        var bytes = await File.ReadAllBytesAsync(ProfilePath);
        Assert.Equal(custom, await CalibrationStore.LoadAsync(ProfilePath));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(ProfilePath));
    }

    [Fact]
    public async Task InvalidSavedJsonIsReportedWithoutOverwritingTheFile()
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(ProfilePath, "{invalid");
        await Assert.ThrowsAsync<JsonException>(() => CalibrationStore.LoadAsync(ProfilePath));
        Assert.Equal("{invalid", await File.ReadAllTextAsync(ProfilePath));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public async Task InvalidAutoPauseCannotReplaceTheSavedProfile(double seconds)
    {
        var original = await CalibrationStore.LoadAsync(ProfilePath);
        await Assert.ThrowsAsync<InvalidDataException>(() => CalibrationStore.SaveAsync(original with { AutoPauseAfterSeconds = seconds }, ProfilePath));
        Assert.Equal(original, await CalibrationStore.LoadAsync(ProfilePath));
    }

    [Fact]
    public async Task AProfileForAnotherFirmwareCannotReplaceTheSavedProfile()
    {
        var original = await CalibrationStore.LoadAsync(ProfilePath);
        await Assert.ThrowsAsync<InvalidDataException>(() => CalibrationStore.SaveAsync(original with { SignalDefinition = "other" }, ProfilePath));
        Assert.Equal(original, await CalibrationStore.LoadAsync(ProfilePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
