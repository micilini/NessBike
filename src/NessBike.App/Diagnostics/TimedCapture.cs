using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using NessBike.App.ViewModels;

namespace NessBike.App.Diagnostics;

/// <summary>Records one explicitly requested, bounded trial on an exact capture endpoint.</summary>
public static class TimedCapture
{
    private static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static async Task RunAsync(MainWindow window, DashboardViewModel dashboard, string requestPath)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(requestPath))!;
        var diagnostics = dashboard.Diagnostics;
        TrialRequest? request = null;
        var clock = new Stopwatch();
        var inputWait = new Stopwatch();
        string state = "Preparing";
        string? error = null;
        try
        {
            request = JsonSerializer.Deserialize<TrialRequest>(await File.ReadAllTextAsync(requestPath))
                ?? throw new InvalidDataException("The capture request is empty.");
            if (string.IsNullOrWhiteSpace(request.EndpointId) || string.IsNullOrWhiteSpace(request.Label) ||
                request.DurationSeconds is < 1 or > 180 || request.WaitForInputSeconds is < 0 or > 120)
                throw new InvalidDataException("Specify an audio input, a label, a duration of 1 to 180 seconds, and an input wait time of 0 to 120 seconds.");

            dashboard.IsSettingsOpen = true;
            inputWait.Start();
            do
            {
                diagnostics.RefreshDevicesCommand.Execute(null);
                diagnostics.SelectedEndpoint = diagnostics.Endpoints.SingleOrDefault(endpoint => endpoint.Id == request.EndpointId)
                    ?? throw new InvalidOperationException("The requested audio input was not found. No other input will be used.");
                if (diagnostics.SelectedEndpoint.State == "Active") break;
                if (inputWait.Elapsed.TotalSeconds >= request.WaitForInputSeconds) break;
                if (File.Exists(Path.Combine(directory, "stop.request")))
                    throw new OperationCanceledException("Waiting for the audio input was canceled.");
                state = "WaitingForInput";
                dashboard.StatusText = diagnostics.Status = "Waiting for the external microphone to become available.";
                await WriteStatusAsync();
                await Task.Delay(250);
            } while (window.IsVisible);
            inputWait.Stop();
            if (diagnostics.SelectedEndpoint.State != "Active")
                throw new InvalidOperationException("The external audio input is disconnected or unavailable. Check the connection.");

            dashboard.StatusText = request.Label;
            dashboard.GaugeCaption = "Audio diagnostics";
            window.Title = "NessBike · Audio input diagnostics";
            diagnostics.SourceIndex = 0;
            diagnostics.ChannelNumber = 1;
            diagnostics.RecordWav = true;
            await diagnostics.StartCommand.ExecuteAsync(null);
            if (diagnostics.IsIdle) throw new InvalidOperationException(diagnostics.Status);

            clock.Start();
            state = "Recording";
            diagnostics.MarkerText = "START — " + request.Label;
            diagnostics.MarkCommand.Execute(null);
            while (clock.Elapsed.TotalSeconds < request.DurationSeconds)
            {
                if (diagnostics.IsIdle) throw new OperationCanceledException("Audio capture was stopped from the window.");
                if (diagnostics.CaptureError is { } failure) throw new IOException(failure);
                if (File.Exists(Path.Combine(directory, "stop.request")))
                {
                    state = "Stopped";
                    break;
                }
                int remaining = Math.Max(0, request.DurationSeconds - (int)clock.Elapsed.TotalSeconds);
                diagnostics.Status = string.Create(DisplayCulture, $"{request.Label} · {remaining} s remaining");
                await WriteStatusAsync();
                await Task.Delay(500);
            }
            diagnostics.MarkerText = "END — " + request.Label;
            diagnostics.MarkCommand.Execute(null);
            if (state == "Recording") state = "Completed";
        }
        catch (Exception ex)
        {
            state = "Failed";
            error = ex.Message;
        }
        finally
        {
            clock.Stop();
            inputWait.Stop();
            await diagnostics.StopCommand.ExecuteAsync(null);
            if (diagnostics.CaptureError is { } failure)
            {
                state = "Failed";
                error ??= failure;
            }
            if (error is null && diagnostics.Snapshot is null)
            {
                state = "Failed";
                error = "The audio input did not provide any samples.";
            }
            diagnostics.Status = error is null
                ? "Recording stopped. Review the analysis before continuing."
                : "Audio diagnostic capture interrupted: " + error;
            dashboard.StatusText = diagnostics.Status;
            await WriteStatusAsync();
        }

        async Task WriteStatusAsync()
        {
            var snapshot = diagnostics.Snapshot;
            var status = new
            {
                SchemaVersion = 1, State = state, Utc = DateTime.UtcNow,
                Source = "RealCapture", EndpointId = request?.EndpointId, request?.Label,
                request?.DurationSeconds, ElapsedSeconds = clock.Elapsed.TotalSeconds,
                request?.WaitForInputSeconds, WaitingSeconds = inputWait.Elapsed.TotalSeconds,
                Frames = snapshot?.Frames ?? 0, Peak = snapshot?.Analysis.Peak,
                Rms = snapshot?.Analysis.Rms, DroppedBuffers = snapshot?.DroppedBuffers ?? 0,
                RecordingFolder = diagnostics.OutputFolder, Error = error,
                PhysicalValidation = "INCONCLUSIVE", Fallback = "None"
            };
            string path = Path.Combine(directory, "status.json");
            await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(status, JsonOptions));
            File.Move(path + ".tmp", path, true);
        }
    }

    private sealed record TrialRequest(string EndpointId, int DurationSeconds, string Label, int WaitForInputSeconds = 0);
}
