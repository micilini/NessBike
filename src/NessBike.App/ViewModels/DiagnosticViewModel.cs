using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NessBike.App.Infrastructure.Audio;
using NessBike.Core.Signals;

namespace NessBike.App.ViewModels;

/// <summary>Coordinates diagnostics; never derives workout metrics from amplitude.</summary>
public partial class DiagnosticViewModel : ObservableObject
{
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");
    private readonly DiagnosticCapture capture;
    private readonly DispatcherTimer timer;
    private readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NessBike", "settings.json");
    private string? savedEndpoint;
    [ObservableProperty] private CaptureEndpoint? selectedEndpoint;
    [ObservableProperty] private int sourceIndex;
    [ObservableProperty] private int channelNumber = 1;
    [ObservableProperty] private bool recordWav;
    [ObservableProperty] private bool isIdle = true;
    [ObservableProperty] private string status = "Ready for audio diagnostics.";
    [ObservableProperty] private string formatText = "Select an audio input to view its format.";
    [ObservableProperty] private string levelText = "No capture";
    [ObservableProperty] private double level;
    [ObservableProperty] private PointCollection waveform = [];
    [ObservableProperty] private string replayPath = "";
    [ObservableProperty] private string markerText = "Bike stationary";
    [ObservableProperty] private string outputFolder = "No recording in this session.";
    public ObservableCollection<CaptureEndpoint> Endpoints { get; } = [];
    public CaptureSnapshot? Snapshot => capture.Latest;
    public string? CaptureError => capture.Error;
    public string SourceLabel => SourceIndex switch { 1 => "SIMULATION · generated audio", 2 => "WAV REPLAY · recorded audio", _ => "LIVE CAPTURE · selected audio input" };

    public DiagnosticViewModel(DiagnosticCapture capture)
    {
        this.capture = capture;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => RefreshSnapshot();
        try
        {
            if (File.Exists(settingsPath)) savedEndpoint = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath))?.EndpointId;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        { Status = "Settings are invalid or inaccessible. Select the audio input again."; }
        RefreshDevices();
    }

    partial void OnSourceIndexChanged(int value) => OnPropertyChanged(nameof(SourceLabel));
    partial void OnSelectedEndpointChanged(CaptureEndpoint? value) => FormatText = value?.Format ?? "No audio input selected.";

    [RelayCommand]
    private void RefreshDevices()
    {
        if (!IsIdle) return;
        try
        {
            string? id = SelectedEndpoint?.Id ?? savedEndpoint;
            Endpoints.Clear();
            foreach (var endpoint in DiagnosticCapture.Enumerate()) Endpoints.Add(endpoint);
            SelectedEndpoint = Endpoints.FirstOrDefault(e => e.Id == id);
            if (Endpoints.Count == 0) Status = "No audio inputs found. Check your Windows recording devices.";
        }
        catch (Exception ex) { Status = $"Unable to list audio inputs: {ex.Message}"; }
    }

    [RelayCommand]
    private void ChooseReplay()
    {
        if (!IsIdle) return;
        var dialog = new OpenFileDialog { Filter = "WAV recording|*.wav", Title = "Select a local recording" };
        if (dialog.ShowDialog() == true) { ReplayPath = dialog.FileName; SourceIndex = 2; }
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (!IsIdle) return;
        try
        {
            var source = SourceIndex switch { 1 => SignalSource.Simulation, 2 => SignalSource.Replay, _ => SignalSource.RealCapture };
            await capture.StartAsync(source, SelectedEndpoint?.Id, ChannelNumber - 1, ReplayPath, RecordWav);
            IsIdle = false;
            Status = "Audio capture started. Signal amplitude does not indicate pedal events.";
            OutputFolder = capture.Folder ?? "Preview only · no recording saved to disk.";
            if (SelectedEndpoint is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
                await File.WriteAllTextAsync(settingsPath + ".tmp", JsonSerializer.Serialize(new Settings(1, SelectedEndpoint.Id)));
                File.Move(settingsPath + ".tmp", settingsPath, true);
            }
            timer.Start();
        }
        catch (Exception ex)
        {
            await capture.StopAsync();
            IsIdle = true;
            Status = $"Audio capture unavailable: {ex.Message} Check the audio input and Windows microphone permissions.";
        }
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        timer.Stop();
        try { await capture.StopAsync(); Status = capture.Error is null ? "Audio capture stopped. Device released." : $"Audio capture interrupted: {capture.Error}"; }
        catch (Exception ex) { Status = $"Unable to finalize recording files: {ex.Message}"; }
        finally { IsIdle = true; }
    }

    [RelayCommand]
    private void Mark()
    {
        if (IsIdle) return;
        capture.Mark(MarkerText);
        Status = $"Marker added: {MarkerText}";
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (capture.Folder is { } folder && Directory.Exists(folder))
            Process.Start(new ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
    }

    private void RefreshSnapshot()
    {
        if (capture.Error is { } error) Status = $"Audio stream interrupted: {error}. Stop the capture before trying again.";
        if (capture.Latest is not { } snapshot) return;
        Level = Math.Clamp(snapshot.Analysis.Peak * 100, 0, 100);
        LevelText = string.Create(DisplayCulture, $"Peak {snapshot.Analysis.Peak:F4} · RMS {snapshot.Analysis.Rms:F4} · Clipped samples {snapshot.Analysis.ClippedSamples} · Dropped buffers {snapshot.DroppedBuffers}");
        FormatText = snapshot.Format;
        var samples = snapshot.Analysis.Waveform;
        var points = new PointCollection(samples.Length);
        for (int i = 0; i < samples.Length; i++) points.Add(new Point(i * 800.0 / Math.Max(1, samples.Length - 1), 80 - Math.Clamp(samples[i], -1, 1) * 70));
        points.Freeze();
        Waveform = points;
    }

    public async Task CloseAsync() { timer.Stop(); await capture.StopAsync(); }
    private sealed record Settings(int SchemaVersion, string EndpointId);
}
