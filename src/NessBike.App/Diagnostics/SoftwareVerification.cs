using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using NessBike.App.Infrastructure.Audio;
using NessBike.App.ViewModels;
using NessBike.Core.Signals;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;

namespace NessBike.App.Diagnostics;

/// <summary>Explicit software-only smoke verification; never opens a real microphone.</summary>
public static class SoftwareVerification
{
    public static async Task RunAsync(MainWindow window, DashboardViewModel dashboard, string output)
    {
        Directory.CreateDirectory(output);
        var vm = dashboard.Diagnostics;
        if (dashboard.IsSettingsOpen || dashboard.SpeedKmh is not null)
            throw new InvalidOperationException("The default dashboard must hide diagnostics and uncalibrated metrics.");
        await SaveWindowAsync(window, Path.Combine(output, "dashboard-ready.png"));
        var endpoints = DiagnosticCapture.Enumerate();
        await File.WriteAllTextAsync(Path.Combine(output, "endpoints.json"), JsonSerializer.Serialize(endpoints, new JsonSerializerOptions { WriteIndented = true }));
        var capture = new DiagnosticCapture();
        try
        {
            await capture.StartAsync(SignalSource.RealCapture, null, 0, null, false);
            throw new InvalidOperationException("Missing endpoint was incorrectly accepted.");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("explicitly")) { }
        var renderEndpoint = DiagnosticCapture.Enumerate(DataFlow.Render).First();
        try
        {
            await capture.StartAsync(SignalSource.RealCapture, renderEndpoint.Id, 0, null, false);
            throw new InvalidOperationException("A render endpoint was incorrectly accepted as input.");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not an audio capture input")) { }
        string invalidTrialDirectory = Path.Combine(output, "invalid-timed-trial");
        Directory.CreateDirectory(invalidTrialDirectory);
        string invalidTrialRequest = Path.Combine(invalidTrialDirectory, "request.json");
        await File.WriteAllTextAsync(invalidTrialRequest, JsonSerializer.Serialize(new
        {
            EndpointId = renderEndpoint.Id, DurationSeconds = 181, Label = "Invalid duration — no capture"
        }));
        await TimedCapture.RunAsync(window, dashboard, invalidTrialRequest);
        using (var rejectedTrial = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(invalidTrialDirectory, "status.json"))))
        {
            var rejected = rejectedTrial.RootElement;
            if (rejected.GetProperty("State").GetString() != "Failed" || rejected.GetProperty("Frames").GetInt64() != 0 ||
                rejected.GetProperty("Fallback").GetString() != "None")
                throw new InvalidDataException("An invalid timed trial must fail without capturing or falling back.");
        }
        await capture.StartAsync(SignalSource.Simulation, null, 0, null, true);
        await Task.Delay(1100);
        capture.Mark("Synthetic software verification");
        await capture.StopAsync();
        string wav = Path.Combine(capture.Folder!, "capture.wav");
        using (var report = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(capture.Folder!, "analysis.json"))))
        using (var saved = new WaveFileReader(wav))
        {
            var root = report.RootElement;
            if (root.GetProperty("Source").GetString() != nameof(SignalSource.Simulation) ||
                root.GetProperty("FramesRecorded").GetInt64() != saved.Length / saved.WaveFormat.BlockAlign ||
                Math.Abs(root.GetProperty("Channels")[0].GetProperty("Peak").GetDouble() - .6) > .000001)
                throw new InvalidDataException("The diagnostic report does not match the saved WAV.");
        }
        if (!File.Exists(Path.Combine(capture.Folder!, "summary.md")) ||
            !File.ReadAllText(Path.Combine(capture.Folder!, "markers.csv")).Contains("Synthetic software verification"))
            throw new InvalidDataException("The diagnostic bundle is incomplete.");
        using (var reader = new WaveFileReader(wav))
            if (reader.Length == 0 || reader.WaveFormat.SampleRate != 48000)
                throw new InvalidDataException("Generated WAV did not reopen correctly.");
        await capture.StartAsync(SignalSource.Replay, null, 0, wav, false);
        await Task.Delay(1200);
        await capture.StopAsync();
        if (capture.Error is not null || capture.Latest is null) throw new InvalidOperationException("Replay failed.");
        vm.SourceIndex = 1;
        await vm.StartCommand.ExecuteAsync(null);
        await Task.Delay(700);
        dashboard.IsSettingsOpen = true;
        await SaveWindowAsync(window, Path.Combine(output, "diagnostic-simulation.png"));
        await vm.StopCommand.ExecuteAsync(null);
        await dashboard.ShowPreviewCommand.ExecuteAsync(null);
        await Task.Delay(1800);
        if (dashboard.SpeedKmh is not > 0 || dashboard.IsSettingsOpen)
            throw new InvalidOperationException("The opt-in dashboard preview did not start correctly.");
        await SaveWindowAsync(window, Path.Combine(output, "dashboard-simulation.png"));
        dashboard.PrimaryActionCommand.Execute(null);
        await Task.Delay(150);
        string pausedTime = dashboard.ElapsedText;
        await Task.Delay(200);
        if (pausedTime != dashboard.ElapsedText) throw new InvalidOperationException("Manual pause did not freeze the dashboard clock.");
        dashboard.ResetCommand.Execute(null);
        if (dashboard.DistanceText != "0.000" || dashboard.ElapsedText != "00:00:00" || dashboard.CaloriesText != "0.00")
            throw new InvalidOperationException("Reset did not clear the demonstration.");
        await dashboard.LeavePreviewAsync(startDetection: false);
        if (dashboard.SpeedKmh is not null || dashboard.IsPreview)
            throw new InvalidOperationException("Preview values leaked into real bike mode.");
        window.Width = 700;
        window.Height = 540;
        await SaveWindowAsync(window, Path.Combine(output, "dashboard-compact.png"));
        var measuredProfile = await CalibrationStore.LoadAsync();
        if (measuredProfile is not null)
        {
            await dashboard.CloseAsync();
            var calibrated = new DashboardViewModel(new DiagnosticViewModel(new DiagnosticCapture()),
                new UsbSensorViewModel(new ArduinoConnection()), measuredProfile);
            window.DataContext = calibrated;
            await Task.Delay(150);
            if (calibrated.SpeedKmh != 0 || calibrated.DistanceText != "0.000" || calibrated.CaloriesText != "0.00" ||
                calibrated.ElapsedText != "00:00:00" || calibrated.ShowPulseCounter || !calibrated.HasCalibration)
                throw new InvalidOperationException("The measured profile did not initialize the workout dashboard correctly.");
            await SaveWindowAsync(window, Path.Combine(output, "dashboard-calibrated-ready.png"));
        }
        await File.WriteAllTextAsync(Path.Combine(output, "software-verification.json"), JsonSerializer.Serialize(new
        {
            Status = "PASS_SOFTWARE", RealCapture = "NOT_PERFORMED", Hardware = "BLOCKED",
            Endpoints = endpoints.Count, SyntheticWav = wav, ReplayFrames = capture.Latest.Frames,
            MissingEndpointRejected = true, DashboardPreviewPauseReset = true, RealMetricsRemainUnavailable = true,
            DiagnosticReportMatchesWav = true,
            RenderEndpointRejected = true, InvalidTimedTrialRejectedWithoutCapture = true,
            MeasuredProfileLoaded = measuredProfile is not null,
            MeasuredProfile = measuredProfile?.Profile,
            CalibratedReadyUiVerified = measuredProfile is not null,
            Utc = DateTime.UtcNow
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static async Task SaveWindowAsync(MainWindow window, string path)
    {
        bool wasTopmost = window.Topmost;
        try
        {
            window.Topmost = true;
            window.Activate();
            window.UpdateLayout();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Task.Delay(200);
            var content = (FrameworkElement)window.Content;
            var topLeft = content.PointToScreen(new Point(0, 0));
            var bottomRight = content.PointToScreen(new Point(content.ActualWidth, content.ActualHeight));
            int width = (int)Math.Round(bottomRight.X - topLeft.X);
            int height = (int)Math.Round(bottomRight.Y - topLeft.Y);
            using var bitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen((int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y), 0, 0,
                    bitmap.Size, System.Drawing.CopyPixelOperation.SourceCopy);
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
        finally { window.Topmost = wasTopmost; }
    }
}
