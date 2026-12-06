using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NessBike.App.Diagnostics;
using NessBike.Core.Sessions;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.Infrastructure.Audio;

namespace NessBike.App.ViewModels;

/// <summary>Presents a quiet dashboard and keeps acquisition details in a separate panel.</summary>
public partial class DashboardViewModel : ObservableObject
{
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");
    private readonly DispatcherTimer timer;
    private DemonstrationRide? demonstration;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPanelOpen))] private bool isSettingsOpen;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DemoButtonText))] private bool isPreview;
    [ObservableProperty] private double? speedKmh;
    [ObservableProperty] private double? distanceValue;
    [ObservableProperty] private double? caloriesValue;
    [ObservableProperty] private bool animateMetrics;
    [ObservableProperty] private string distanceText = "—";
    [ObservableProperty] private string elapsedText = "—";
    [ObservableProperty] private string caloriesText = "—";
    [ObservableProperty] private string statusText = "Waiting for Arduino over USB";
    [ObservableProperty] private string gaugeCaption = "Not calibrated";
    [ObservableProperty] private string primaryActionText = "Connect bike";
    [ObservableProperty] private string primaryIcon = "Connection";
    private DiagnosticViewModel? diagnostics;
    public DiagnosticViewModel Diagnostics => diagnostics ??= new(new DiagnosticCapture());
    public UsbSensorViewModel Sensor { get; }
    public string SourceBadge => IsPreview ? "SIMULATION" : Sensor.IsConnected ? "BIKE · USB" :
        Sensor.IsConnecting ? "FINDING BIKE" : "BIKE · DISCONNECTED";
    public string MetricHint => IsPreview ? "Demo" : ride is null ? "Not calibrated" : ReferenceLabel;
    public string CaloriesHint => IsPreview ? "Demo" : ride?.Calibration.Profile.KilocaloriesPerEvent is null ? "Not calibrated" :
        ride.Calibration.IsDefault ? "Default estimate" : "Console estimate";
    public string TimeHint => IsPreview || ride is not null ? "Excluding pauses" : "Set up your workout";
    public string FooterText => IsPreview ? "Simulated data · dashboard preview" : ride is null ?
        "Open Calibration to set up your bike" : ReferenceLabel + " · Auto-pause after " + ride.Calibration.AutoPauseAfterSeconds.ToString("0.#", DisplayCulture) + " s";
    public bool ShowPulseCounter => !IsPreview && ride is null && Sensor.HasReading;
    public bool ShowReset => IsPreview || ride is not null || Sensor.HasReading;
    public string ResetLabel => IsPreview ? "Reset" : ride is null ? "Reset count" : "Reset workout";

    public DashboardViewModel(DiagnosticViewModel? diagnostics, UsbSensorViewModel sensor,
        StoredBikeCalibration? calibration = null, string? calibrationError = null, bool showCalibrationTip = false,
        Func<StoredBikeCalibration, Task>? saveCalibration = null)
    {
        this.diagnostics = diagnostics;
        Sensor = sensor;
        ride = calibration is null ? null : new(sensor, calibration);
        this.calibrationError = calibrationError;
        this.saveCalibration = saveCalibration ?? CalibrationStore.SaveAsync;
        Calibration = new(calibration ?? CalibrationStore.CreateDefault(), ApplyCalibrationAsync);
        ShowCalibrationTip = showCalibrationTip;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => { if (IsPreview) RefreshPreview(); else RefreshBike(); };
        timer.Start();
        sensor.PropertyChanged += (_, _) => { if (!IsPreview) RefreshBike(); };
        RefreshBike();
    }

    partial void OnIsPreviewChanged(bool value)
    {
        OnPropertyChanged(nameof(SourceBadge));
        OnPropertyChanged(nameof(MetricHint));
        OnPropertyChanged(nameof(CaloriesHint));
        OnPropertyChanged(nameof(TimeHint));
        OnPropertyChanged(nameof(FooterText));
        OnPropertyChanged(nameof(ShowPulseCounter));
        OnPropertyChanged(nameof(ShowReset));
        OnPropertyChanged(nameof(ResetLabel));
        ResetCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ToggleSettings()
    {
        if (Calibration.IsSaving) return;
        IsCalibrationOpen = ShowCalibrationTip = false;
        IsSettingsOpen = !IsSettingsOpen;
    }

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (!IsPreview)
        {
            if (diagnostics is not null) await diagnostics.StopCommand.ExecuteAsync(null);
            if (ride is not null && Sensor.IsConnected) await ride.ToggleAsync();
            else if (ride is null && Sensor.IsConnected) await Sensor.StopAsync();
            else await Sensor.StartAsync();
            RefreshBike();
            return;
        }
        demonstration!.Toggle();
        timer.Start();
        RefreshPreview();
    }

    private bool CanReset() => IsPreview || (ride is not null || Sensor.HasReading) && !Sensor.IsConnecting && !(ride?.IsBusy ?? false);

    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ResetAsync()
    {
        if (!IsPreview)
        {
            if (ride is not null) await ride.ResetAsync();
            else Sensor.ResetCounter();
            RefreshBike();
            return;
        }
        demonstration!.Reset();
        timer.Stop();
        RefreshPreview();
    }

    private void RefreshBike()
    {
        if (ride is not null) { RefreshWorkout(); return; }
        StatusText = Sensor.StatusText;
        PrimaryActionText = Sensor.IsConnecting ? "Recognizing…" : Sensor.IsConnected ? "Disconnect" : "Connect bike";
        PrimaryIcon = Sensor.IsConnected ? "LinkOff" : "Connection";
        OnPropertyChanged(nameof(SourceBadge));
        OnPropertyChanged(nameof(ShowPulseCounter));
        OnPropertyChanged(nameof(ShowReset));
        ResetCommand.NotifyCanExecuteChanged();
    }

    public async Task CloseAsync()
    {
        timer.Stop();
        if (ride is not null) await ride.CloseAsync();
        await Sensor.CloseAsync();
        if (diagnostics is not null) await diagnostics.CloseAsync();
    }
}
