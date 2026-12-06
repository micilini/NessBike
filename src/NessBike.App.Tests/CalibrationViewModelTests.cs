using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;

namespace NessBike.App.Tests;

public sealed class CalibrationViewModelTests
{
    [Fact]
    public async Task SavingAcceptsDecimalCommasAndMarksEditedFactorsAsCustom()
    {
        StoredBikeCalibration? saved = null;
        var model = new CalibrationViewModel(CalibrationStore.CreateDefault(), value => { saved = value; return Task.CompletedTask; });
        model.MetresPerPulse = "4,2";
        model.CaloriesPerPulse = "0,12";
        model.AutoPauseSeconds = "6";
        await model.SaveCommand.ExecuteAsync(null);
        Assert.NotNull(saved);
        Assert.Equal(4.2, saved.Profile.MetresPerEvent);
        Assert.Equal(0.12, saved.Profile.KilocaloriesPerEvent);
        Assert.Equal(6, saved.AutoPauseAfterSeconds);
        Assert.False(saved.IsDefault);
        Assert.Equal("", model.ErrorText);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("3,6.1")]
    public async Task InvalidFactorsDoNotReachStorage(string factor)
    {
        bool saved = false;
        var model = new CalibrationViewModel(CalibrationStore.CreateDefault(), _ => { saved = true; return Task.CompletedTask; });
        model.MetresPerPulse = factor;
        await model.SaveCommand.ExecuteAsync(null);
        Assert.False(saved);
        Assert.NotEmpty(model.ErrorText);
        Assert.False(model.IsSaving);
    }

    [Fact]
    public void ConsoleRunsCalculateIndependentFactors()
    {
        var model = CreateModel();
        model.ConsoleRevolutions = "100";
        model.ConsolePulses = "200";
        model.ConsoleKilometres = "0,36";
        model.ConsoleCalories = "8,9";
        model.CalculateFactorsCommand.Execute(null);
        var profile = model.BuildProfile();
        Assert.Equal(1.8, profile.Profile.MetresPerEvent);
        Assert.Equal(0.0445, profile.Profile.KilocaloriesPerEvent);
        Assert.Equal(2, profile.Profile.EventsPerCrankRevolution);
        Assert.True(profile.Profile.CrankMotionConfirmed);
        Assert.False(profile.IsDefault);
    }

    [Fact]
    public void AConsoleWithoutCalorieReadingsLeavesCaloriesUnavailable()
    {
        var model = CreateModel();
        model.ConsoleRevolutions = model.ConsolePulses = "100";
        model.ConsoleKilometres = "0.36";
        model.CalculateFactorsCommand.Execute(null);
        Assert.Null(model.BuildProfile().Profile.KilocaloriesPerEvent);
    }

    [Theory]
    [InlineData("1,000")]
    [InlineData("1.000")]
    [InlineData("1.5")]
    [InlineData("-1")]
    public void AmbiguousOrFractionalPulseCountsAreNotSilentlyRescaled(string pulses)
    {
        var model = CreateModel();
        model.ConsoleRevolutions = "100";
        model.ConsolePulses = pulses;
        model.ConsoleKilometres = "0.36";
        model.CalculateFactorsCommand.Execute(null);
        Assert.NotEmpty(model.ErrorText);
        Assert.Equal("3.6", model.MetresPerPulse);
    }

    [Fact]
    public async Task CancelingRestorePreservesEditsAndDoesNotSave()
    {
        bool saved = false;
        var model = new CalibrationViewModel(CalibrationStore.CreateDefault(), _ => { saved = true; return Task.CompletedTask; }, () => false);
        model.MetresPerPulse = "7";
        await model.RestoreDefaultsCommand.ExecuteAsync(null);
        Assert.False(saved);
        Assert.Equal("7", model.MetresPerPulse);
    }

    [Fact]
    public async Task ConfirmingRestoreSavesExactlyTheBundledTestedBikeProfile()
    {
        StoredBikeCalibration? saved = null;
        int confirmations = 0;
        var model = new CalibrationViewModel(CalibrationStore.CreateDefault(), value => { saved = value; return Task.CompletedTask; },
            () => { confirmations++; return true; });
        model.MetresPerPulse = "7";
        model.AutoPauseSeconds = "20";
        model.ConsolePulses = "200";
        model.ConsoleKilometres = "1";
        model.ConsoleRevolutions = "100";
        await model.RestoreDefaultsCommand.ExecuteAsync(null);
        Assert.Equal(1, confirmations);
        Assert.Equal(CalibrationStore.CreateDefault(), saved);
    }

    [Fact]
    public async Task SavingConsoleInputsCalculatesFactorsEvenWithoutPressingCalculate()
    {
        StoredBikeCalibration? saved = null;
        var model = new CalibrationViewModel(CalibrationStore.CreateDefault(), value => { saved = value; return Task.CompletedTask; });
        model.ConsoleRevolutions = "100";
        model.ConsolePulses = "200";
        model.ConsoleKilometres = "0.36";
        model.ConsoleCalories = "8.9";
        await model.SaveCommand.ExecuteAsync(null);
        Assert.NotNull(saved);
        Assert.False(saved.IsDefault);
        Assert.Equal(1.8, saved.Profile.MetresPerEvent);
        Assert.Equal(0.0445, saved.Profile.KilocaloriesPerEvent);
    }

    [Fact]
    public void EditingCalculatedFactorsDoesNotKeepOutdatedMeasurementEvidence()
    {
        var model = CreateModel();
        model.ConsolePulses = model.ConsoleRevolutions = "100";
        model.ConsoleKilometres = "0.36";
        model.CalculateFactorsCommand.Execute(null);
        model.MetresPerPulse = "4";
        Assert.DoesNotContain("100 accepted pulses", model.BuildProfile().Profile.Evidence);
    }

    private static CalibrationViewModel CreateModel() => new(CalibrationStore.CreateDefault(), _ => Task.CompletedTask);
}
