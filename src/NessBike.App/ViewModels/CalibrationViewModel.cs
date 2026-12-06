using System.Globalization;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NessBike.App.Infrastructure.Storage;
using NessBike.Core.Calibration;
using NessBike.Core.Sensors;

namespace NessBike.App.ViewModels;

/// <summary>Edits console reference factors and validates them before saving.</summary>
public partial class CalibrationViewModel : ObservableObject
{
    private readonly Func<StoredBikeCalibration, Task> save;
    private readonly Func<bool> confirmRestore;
    private StoredBikeCalibration source;
    private string? measuredTrial;
    [ObservableProperty] private string profileName = "";
    [ObservableProperty] private string metresPerPulse = "";
    [ObservableProperty] private string caloriesPerPulse = "";
    [ObservableProperty] private string pulsesPerRevolution = "";
    [ObservableProperty] private string autoPauseSeconds = "8";
    [ObservableProperty] private bool crankMotionConfirmed;
    [ObservableProperty] private string errorText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEditable))] private bool isSaving;
    public bool IsEditable => !IsSaving;

    public CalibrationViewModel(StoredBikeCalibration calibration, Func<StoredBikeCalibration, Task> save,
        Func<bool>? confirmRestore = null)
    {
        this.save = save;
        this.confirmRestore = confirmRestore ?? ConfirmRestore;
        source = calibration;
        Load(calibration);
    }

    public void Load(StoredBikeCalibration calibration)
    {
        source = calibration;
        measuredTrial = null;
        ProfileName = calibration.Profile.Name;
        MetresPerPulse = Format(calibration.Profile.MetresPerEvent);
        CaloriesPerPulse = Format(calibration.Profile.KilocaloriesPerEvent);
        PulsesPerRevolution = Format(calibration.Profile.EventsPerCrankRevolution);
        AutoPauseSeconds = Format(calibration.AutoPauseAfterSeconds);
        CrankMotionConfirmed = calibration.Profile.CrankMotionConfirmed;
        ConsolePulses = ConsoleKilometres = ConsoleCalories = ConsoleRevolutions = CalculationText = "";
        trialInputsDirty = false;
        ErrorText = "";
    }

    internal StoredBikeCalibration BuildProfile()
    {
        if (string.IsNullOrWhiteSpace(ProfileName)) throw new ArgumentException("Enter a profile name.");
        double? metres = ParseFactor(MetresPerPulse, "Metres per pulse");
        double? calories = ParseFactor(CaloriesPerPulse, "Calories per pulse");
        double? turns = ParseFactor(PulsesPerRevolution, "Pulses per revolution");
        double pause = ParseFactor(AutoPauseSeconds, "Auto-pause") ?? throw new ArgumentException("Enter the auto-pause delay.");
        if (pause is < 1 or > 60) throw new ArgumentException("Auto-pause must be between 1 and 60 seconds.");
        if (CrankMotionConfirmed && turns is null) throw new ArgumentException("Enter pulses per revolution before confirming the crank count.");
        var profile = source.Profile with
        {
            Name = ProfileName.Trim(), MetresPerEvent = metres, KilocaloriesPerEvent = calories,
            EventsPerCrankRevolution = turns, CrankMotionConfirmed = CrankMotionConfirmed
        };
        if (measuredTrial is null && profile == source.Profile && pause == source.AutoPauseAfterSeconds) return source;
        var defaults = CalibrationStore.CreateDefault();
        bool isDefault = measuredTrial is null && source.IsDefault &&
            metres == defaults.Profile.MetresPerEvent && calories == defaults.Profile.KilocaloriesPerEvent &&
            turns == defaults.Profile.EventsPerCrankRevolution && CrankMotionConfirmed == defaults.Profile.CrankMotionConfirmed;
        profile = profile with { Evidence = isDefault ? defaults.Profile.Evidence :
            measuredTrial ?? "User-entered console reference factors. Verify against the intended bike; calories remain estimates." };
        profile.Validate();
        return new(profile, pause, SensorProtocol.SignalDefinition,
            isDefault ? defaults.MeasuredAtUtc : DateTimeOffset.UtcNow,
            isDefault ? defaults.Method : measuredTrial ?? "Factors entered in the NessBike calibration panel.")
        { IsDefault = isDefault };
    }

    private bool CanSave() => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        ErrorText = "";
        IsSaving = true;
        try
        {
            if (trialInputsDirty && HasTrialInput)
            {
                CalculateFactors();
                if (ErrorText.Length != 0) return;
            }
            await save(BuildProfile());
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException)
        { ErrorText = ex.Message; }
        finally { IsSaving = false; }
    }

    partial void OnIsSavingChanged(bool value)
    {
        SaveCommand.NotifyCanExecuteChanged();
        RestoreDefaultsCommand.NotifyCanExecuteChanged();
    }
    partial void OnMetresPerPulseChanged(string value) => measuredTrial = null;
    partial void OnCaloriesPerPulseChanged(string value) => measuredTrial = null;
    partial void OnPulsesPerRevolutionChanged(string value) => measuredTrial = null;
    partial void OnCrankMotionConfirmedChanged(bool value) => measuredTrial = null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task RestoreDefaultsAsync()
    {
        if (!confirmRestore()) return;
        Load(CalibrationStore.CreateDefault());
        await SaveAsync();
    }

    private static bool ConfirmRestore()
    {
        const string message = "Restore the reference measured on the tested bike?\n\n" +
            "Distance: 3.6 metres per pulse\nCalories: 0.089 kcal per pulse\n" +
            "Pedal count: 1 pulse per revolution\nAuto-pause: 8 seconds\n\n" +
            "Your current workout will be saved before the default profile is applied.";
        var owner = Application.Current?.MainWindow;
        return (owner is null
            ? MessageBox.Show(message, "Restore default calibration", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            : MessageBox.Show(owner, message, "Restore default calibration", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No))
            == MessageBoxResult.Yes;
    }

    private static string Format(double? value) => value?.ToString("0.########", CultureInfo.InvariantCulture) ?? "";

    private static double? ParseFactor(string text, string label)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
            !double.IsFinite(value) || value <= 0)
            throw new ArgumentException(label + " must be a positive number.");
        return value;
    }
}
