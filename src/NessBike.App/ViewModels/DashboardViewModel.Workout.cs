using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.Input;
using NessBike.App.Infrastructure.Storage;
using NessBike.Core.Sessions;

namespace NessBike.App.ViewModels;

public partial class DashboardViewModel
{
    private UsbWorkoutRide? ride;
    private string? calibrationError;
    public bool HasCalibration => ride is not null;
    public string CalibrationText => calibrationError ?? ride?.Calibration.Profile.Name ?? "Waiting for a calibration profile";

    private void RefreshWorkout()
    {
        var snapshot = ride!.Read();
        AnimateMetrics = snapshot.State == WorkoutState.Running;
        DistanceValue = snapshot.DistanceKm;
        CaloriesValue = snapshot.EstimatedKilocalories;
        SpeedKmh = snapshot.SpeedKmh;
        DistanceText = snapshot.DistanceKm?.ToString("0.000", DisplayCulture) ?? "—";
        CaloriesText = snapshot.EstimatedKilocalories?.ToString("0.00", DisplayCulture) ?? "—";
        ElapsedText = TimeSpan.FromSeconds(snapshot.ElapsedSeconds).ToString(@"hh\:mm\:ss", DisplayCulture);
        StatusText = ride.Error ?? ride.AutomaticSaveError ?? snapshot.State switch
        {
            WorkoutState.Ready => Sensor.IsConnected ? "Waiting for pedaling" : Sensor.StatusText,
            WorkoutState.WaitingForMotion => "Waiting for pedaling",
            WorkoutState.ManuallyPaused => "Workout paused",
            WorkoutState.AutoPaused => "Auto-paused · waiting for pedaling",
            WorkoutState.CaptureUnavailable => "Reading interrupted · reconnect and resume",
            WorkoutState.Finished => ride.SavedPath is null ? "Workout finished" : "Workout saved on this computer",
            _ => "Workout in progress"
        };
        GaugeCaption = snapshot.State == WorkoutState.Running && snapshot.SpeedKmh is null ? "Waiting for a steady pace" : ReferenceLabel;
        PrimaryActionText = ride.IsBusy ? "Please wait…" : !Sensor.IsConnected ? "Connect bike" : snapshot.State switch
        {
            WorkoutState.Ready => "Waiting for pedaling",
            WorkoutState.Finished => "New workout",
            WorkoutState.ManuallyPaused or WorkoutState.CaptureUnavailable => "Resume",
            _ => "Pause"
        };
        PrimaryIcon = snapshot.State is WorkoutState.Ready or WorkoutState.Finished or WorkoutState.ManuallyPaused or WorkoutState.CaptureUnavailable ? "Play" : "Pause";
        OnPropertyChanged(nameof(SourceBadge));
        OnPropertyChanged(nameof(ShowPulseCounter));
        OnPropertyChanged(nameof(ShowReset));
        ResetCommand.NotifyCanExecuteChanged();
        FinishWorkoutCommand.NotifyCanExecuteChanged();
    }

    private bool CanFinishWorkout() => ride is { IsBusy: false } && ride.State != WorkoutState.Ready &&
        (ride.State != WorkoutState.Finished || ride.SavedPath is null);

    [RelayCommand(CanExecute = nameof(CanFinishWorkout))]
    private async Task FinishWorkoutAsync()
    {
        await ride!.FinishAsync();
        IsSettingsOpen = false;
        RefreshBike();
    }

    [RelayCommand]
    private void OpenWorkouts()
    {
        string folder = Path.Combine(CalibrationStore.Root, "sessions");
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }
}
