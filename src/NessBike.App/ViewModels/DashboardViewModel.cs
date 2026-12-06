using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NessBike.App.Diagnostics;
using NessBike.Core.Sessions;
using NessBike.App.Infrastructure.Storage;

namespace NessBike.App.ViewModels;

/// <summary>Presents a quiet dashboard and keeps acquisition details in a separate panel.</summary>
public partial class DashboardViewModel : ObservableObject
{
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");
    private readonly DispatcherTimer timer;
    private DemonstrationRide? demonstration;
    [ObservableProperty] private bool isSettingsOpen;
    [ObservableProperty] private bool isPreview;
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
    public DiagnosticViewModel Diagnostics { get; }
    public UsbSensorViewModel Sensor { get; }
    public string SourceBadge => IsPreview ? "SIMULATION" : Sensor.IsConnected ? "BIKE · USB" :
        Sensor.IsConnecting ? "FINDING BIKE" : "BIKE · DISCONNECTED";
    public string MetricHint => IsPreview ? "Demo" : ride is null ? "Not calibrated" : "Console reference";
    public string CaloriesHint => IsPreview ? "Demo" : ride?.Calibration.Profile.KilocaloriesPerEvent is null ? "Not calibrated" : "Console estimate";
    public string TimeHint => IsPreview || ride is not null ? "Excluding pauses" : "Set up your workout";
    public string FooterText => IsPreview ? "Simulated data · dashboard preview" : ride is null ?
        "Sensor pulse monitor · calibration required" : "Console reference · Auto-pause after " + ride.Calibration.AutoPauseAfterSeconds.ToString("0.#", DisplayCulture) + " s";
    public bool ShowPulseCounter => !IsPreview && ride is null && Sensor.HasReading;
    public bool ShowReset => IsPreview || ride is not null || Sensor.HasReading;
    public string ResetLabel => IsPreview ? "Reset" : ride is null ? "Reset count" : "Reset workout";

    public DashboardViewModel(DiagnosticViewModel diagnostics, UsbSensorViewModel sensor,
        StoredBikeCalibration? calibration = null, string? calibrationError = null)
    {
        Diagnostics = diagnostics;
        Sensor = sensor;
        ride = calibration is null ? null : new(sensor, calibration);
        this.calibrationError = calibrationError;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => { if (IsPreview) RefreshPreview(); else RefreshBike(); };
        timer.Start();
        diagnostics.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DiagnosticViewModel.SourceIndex)) OnPropertyChanged(nameof(SourceBadge));
        };
        sensor.PropertyChanged += (_, _) => { if (!IsPreview) RefreshBike(); };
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
    private void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (!IsPreview)
        {
            await Diagnostics.StopCommand.ExecuteAsync(null);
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

    [RelayCommand]
    private async Task ShowPreviewAsync()
    {
        if (ride?.IsBusy == true) return;
        await Diagnostics.StopCommand.ExecuteAsync(null);
        if (ride is not null) await ride.FinishAsync();
        if (ride is not null && ride.State is not (WorkoutState.Ready or WorkoutState.Finished)) return;
        await Sensor.StopAsync();
        demonstration = new DemonstrationRide();
        IsPreview = true;
        IsSettingsOpen = false;
        demonstration.Toggle();
        timer.Start();
        RefreshPreview();
    }

    [RelayCommand]
    private Task UseBikeAsync() => LeavePreviewAsync(true);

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
        Diagnostics.SourceIndex = 0;
        if (ride is not null) await ride.ResetAsync();
        if (startDetection) await Sensor.StartAsync();
        timer.Start();
        RefreshBike();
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
        PrimaryActionText = Sensor.IsConnecting ? "Reconhecendo…" : Sensor.IsConnected ? "Disconnect" : "Connect bike";
        PrimaryIcon = Sensor.IsConnected ? "LinkOff" : "Connection";
        OnPropertyChanged(nameof(SourceBadge));
        OnPropertyChanged(nameof(ShowPulseCounter));
        OnPropertyChanged(nameof(ShowReset));
        ResetCommand.NotifyCanExecuteChanged();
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

    public async Task CloseAsync()
    {
        timer.Stop();
        if (ride is not null) await ride.CloseAsync();
        await Sensor.CloseAsync();
        await Diagnostics.CloseAsync();
    }
}
