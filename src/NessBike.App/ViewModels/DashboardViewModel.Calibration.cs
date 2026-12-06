using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NessBike.App.Infrastructure.Storage;
using NessBike.Core.Sessions;

namespace NessBike.App.ViewModels;

public partial class DashboardViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPanelOpen))] private bool isCalibrationOpen;
    [ObservableProperty] private bool showCalibrationTip;
    private readonly Func<StoredBikeCalibration, Task> saveCalibration;
    public CalibrationViewModel Calibration { get; }
    public bool IsPanelOpen => IsSettingsOpen || IsCalibrationOpen || IsClosing;
    public string ReferenceLabel => ride?.Calibration.IsDefault == true ? "Default reference" : "Console reference";

    [RelayCommand]
    private void OpenCalibration()
    {
        IsSettingsOpen = false;
        ShowCalibrationTip = false;
        Calibration.Load(ride?.Calibration ?? CalibrationStore.CreateDefault());
        IsCalibrationOpen = true;
    }

    [RelayCommand]
    private void ClosePanels()
    {
        if (Calibration.IsSaving) return;
        IsSettingsOpen = IsCalibrationOpen = ShowCalibrationTip = false;
    }

    [RelayCommand]
    private void DismissCalibrationTip() => ShowCalibrationTip = false;

    [RelayCommand]
    private void ResetCalibrationPulses() => Sensor.ResetCounter();

    private async Task ApplyCalibrationAsync(StoredBikeCalibration profile)
    {
        if (ride?.IsBusy == true) throw new InvalidOperationException("Wait for the current workout command to finish.");
        if (ride is not null && ride.Read().Events > 0)
        {
            await ride.FinishAsync();
            if (ride.SavedPath is null) throw new IOException(ride.Error ?? "Save the current workout before changing calibration.");
        }
        await saveCalibration(profile);
        if (ride is not null) await ride.CloseAsync();
        ride = new(Sensor, profile);
        calibrationError = null;
        ShowCalibrationTip = IsCalibrationOpen = false;
        OnPropertyChanged(nameof(HasCalibration));
        OnPropertyChanged(nameof(CalibrationText));
        OnPropertyChanged(nameof(ReferenceLabel));
        OnPropertyChanged(nameof(MetricHint));
        OnPropertyChanged(nameof(CaloriesHint));
        OnPropertyChanged(nameof(FooterText));
        if (!IsPreview) RefreshBike();
    }
}
