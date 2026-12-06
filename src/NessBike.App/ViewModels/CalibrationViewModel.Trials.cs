using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using NessBike.Core.Calibration;
using NessBike.App.Infrastructure.Storage;

namespace NessBike.App.ViewModels;

public partial class CalibrationViewModel
{
    private bool trialInputsDirty;
    [ObservableProperty] private string consolePulses = "";
    [ObservableProperty] private string consoleKilometres = "";
    [ObservableProperty] private string consoleCalories = "";
    [ObservableProperty] private string consoleRevolutions = "";
    [ObservableProperty] private string calculationText = "";
    private bool HasTrialInput => !string.IsNullOrWhiteSpace(ConsolePulses + ConsoleKilometres + ConsoleCalories + ConsoleRevolutions);

    partial void OnConsolePulsesChanged(string value) => trialInputsDirty = true;
    partial void OnConsoleKilometresChanged(string value) => trialInputsDirty = true;
    partial void OnConsoleCaloriesChanged(string value) => trialInputsDirty = true;
    partial void OnConsoleRevolutionsChanged(string value) => trialInputsDirty = true;

    private void LoadReferenceTrial()
    {
        const int pulses = 100;
        var reference = CalibrationStore.CreateDefault().Profile;
        ConsolePulses = pulses.ToString(CultureInfo.InvariantCulture);
        ConsoleRevolutions = Format(pulses / reference.EventsPerCrankRevolution);
        ConsoleKilometres = Format(reference.MetresPerEvent * pulses / 1000);
        ConsoleCalories = Format(reference.KilocaloriesPerEvent * pulses);
        CalculationText = "";
        trialInputsDirty = false;
    }

    [RelayCommand]
    private void CalculateFactors()
    {
        ErrorText = CalculationText = "";
        bool hasUserMeasurements = trialInputsDirty || measuredTrial is not null;
        try
        {
            long pulses = ParseCount(ConsolePulses, "Accepted pulses");
            double kilometres = ParseFactor(ConsoleKilometres, "Console distance") ?? throw new ArgumentException("Enter the distance change shown by your bike's console.");
            double? calories = ParseFactor(ConsoleCalories, "Console calories");
            long revolutions = ParseCount(ConsoleRevolutions, "Pedal revolutions");
            var calculated = BikeCalibrationProfile.FromSeparateTrials(revolutions, kilometres, revolutions, pulses, calories,
                "User-entered original-console and sensor runs with equal counted pedal revolutions.");
            MetresPerPulse = Format(calculated.MetresPerEvent);
            CaloriesPerPulse = Format(calculated.KilocaloriesPerEvent);
            PulsesPerRevolution = Format(calculated.EventsPerCrankRevolution);
            CrankMotionConfirmed = true;
            if (source.IsDefault && hasUserMeasurements) ProfileName = "My bike console reference";
            measuredTrial = hasUserMeasurements ? $"Console and sensor runs covering {Format(revolutions)} pedal revolutions each: " +
                $"{Format(pulses)} accepted pulses, {Format(kilometres)} km, " +
                (calories is null ? "no calorie reference." : $"{Format(calories)} console calories.") : null;
            CalculationText = "Factors calculated. Select Save and apply to use them for your next workout.";
            trialInputsDirty = false;
        }
        catch (ArgumentException ex) { ErrorText = ex.Message; }
    }

    private static long ParseCount(string text, string label)
    {
        if (!long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long value) || value <= 0)
            throw new ArgumentException(label + " must be a positive whole number without separators.");
        return value;
    }
}
