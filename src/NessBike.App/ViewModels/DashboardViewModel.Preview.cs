using CommunityToolkit.Mvvm.Input;
using NessBike.App.Diagnostics;
using NessBike.Core.Sessions;

namespace NessBike.App.ViewModels;

public partial class DashboardViewModel
{
    public string DemoButtonText => IsPreview ? "Use my bike" : "View demo";

    [RelayCommand]
    private Task ToggleDemoAsync() => IsPreview ? LeavePreviewAsync(true) : ShowPreviewAsync();

    [RelayCommand]
    private async Task ShowPreviewAsync()
    {
        if (ride?.IsBusy == true) return;
        if (diagnostics is not null) await diagnostics.StopCommand.ExecuteAsync(null);
        if (ride is not null) await ride.FinishAsync();
        if (ride is not null && ride.State is not (WorkoutState.Ready or WorkoutState.Finished)) return;
        if (ride is not null && ride.Read().Events > 0 && ride.SavedPath is null) return;
        await Sensor.StopAsync();
        demonstration = new DemonstrationRide();
        IsPreview = true;
        IsSettingsOpen = IsCalibrationOpen = ShowCalibrationTip = false;
        demonstration.Toggle();
        timer.Start();
        RefreshPreview();
    }

    public async Task LeavePreviewAsync(bool startDetection)
    {
        timer.Stop();
        demonstration = null;
        IsPreview = false;
        SpeedKmh = null;
        DistanceText = CaloriesText = "—";
        AnimateMetrics = false;
        DistanceValue = CaloriesValue = null;
        ElapsedText = "—";
        GaugeCaption = "Not calibrated";
        StatusText = "Waiting for Arduino over USB";
        PrimaryActionText = "Connect bike";
        PrimaryIcon = "Connection";
        if (diagnostics is not null) diagnostics.SourceIndex = 0;
        if (ride is not null) await ride.ResetAsync();
        if (startDetection) await Sensor.StartAsync();
        timer.Start();
        RefreshBike();
    }

    private void RefreshPreview()
    {
        if (demonstration is null) return;
        var snapshot = demonstration.Read();
        AnimateMetrics = snapshot.State == WorkoutState.Running;
        DistanceValue = snapshot.DistanceKm;
        CaloriesValue = snapshot.EstimatedKilocalories;
        SpeedKmh = snapshot.SpeedKmh;
        DistanceText = snapshot.DistanceKm?.ToString("0.000", DisplayCulture) ?? "—";
        CaloriesText = snapshot.EstimatedKilocalories?.ToString("0.00", DisplayCulture) ?? "—";
        ElapsedText = TimeSpan.FromSeconds(snapshot.ElapsedSeconds).ToString(@"hh\:mm\:ss", DisplayCulture);
        StatusText = snapshot.State switch
        {
            WorkoutState.Ready => "Ready for a new demo",
            WorkoutState.ManuallyPaused => "Demo paused",
            WorkoutState.AutoPaused => "Auto-paused · no motion",
            WorkoutState.WaitingForMotion => "Waiting for the next simulated event",
            _ => "Demo running"
        };
        GaugeCaption = snapshot.State == WorkoutState.Running && snapshot.SpeedKmh is null ? "Waiting for a steady pace" : "Demo";
        bool paused = snapshot.State is WorkoutState.Ready or WorkoutState.ManuallyPaused;
        PrimaryActionText = snapshot.State == WorkoutState.Ready ? "Start" : paused ? "Resume" : "Pause";
        PrimaryIcon = paused ? "Play" : "Pause";
    }
}
