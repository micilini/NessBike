using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NessBike.App.ViewModels;

public partial class DashboardViewModel
{
    private Task? closingTask;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPanelOpen))] private bool isClosing;
    [ObservableProperty] private string closingStatus = "Saving your workout…";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasClosingError))] private string closingError = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRecoveryMessage))] private string recoveryMessage = "";
    public bool HasClosingError => ClosingError.Length != 0;
    public bool HasRecoveryMessage => RecoveryMessage.Length != 0;

    /// <summary>Immediately blocks workout input without disabling the native window or its dispatcher.</summary>
    public void BeginClosing()
    {
        IsClosing = true;
        IsSettingsOpen = IsCalibrationOpen = ShowCalibrationTip = false;
        timer.Stop();
        Sensor.BeginClosing();
        ride?.CancelPendingCommands();
    }

    /// <summary>Shares one finalization operation; a failed save leaves the window open for retry.</summary>
    public Task CloseAsync()
    {
        if (closingTask is null || closingTask.IsFaulted || closingTask.IsCanceled) closingTask = CloseCoreAsync();
        return closingTask;
    }

    private async Task CloseCoreAsync()
    {
        BeginClosing();
        ClosingError = "";
        ClosingStatus = "Saving your workout…";
        try
        {
            IAsyncRelayCommand[] commands = [ResetCommand, FinishWorkoutCommand,
                Calibration.SaveCommand, Calibration.RestoreDefaultsCommand];
            var pending = commands.Where(command => command.IsRunning).Select(command => command.ExecutionTask).OfType<Task>();
            if (PrimaryActionCommand.IsRunning && !Sensor.IsConnecting && PrimaryActionCommand.ExecutionTask is { } primary)
                pending = pending.Append(primary);
            await Task.WhenAll(pending);
            if (ride is not null) await ride.CloseAsync();
            ClosingStatus = "Releasing the USB connection…";
            await Sensor.CloseAsync();
            if (diagnostics is not null) await diagnostics.CloseAsync();
        }
        catch (Exception ex)
        {
            ClosingStatus = "NessBike is still open";
            ClosingError = ex is IOException or UnauthorizedAccessException
                ? "Your workout could not be saved. Check free disk space and folder permissions, then retry closing."
                : "Closing could not be completed. Please retry closing.";
            throw;
        }
    }

    [RelayCommand]
    private void DismissRecovery() => RecoveryMessage = "";
}
