using System.IO;
using System.Text.Json;
using NessBike.App.ViewModels;
using NessBike.Core.Sensors;

namespace NessBike.App.Diagnostics;

/// <summary>Explicit integration check against real USB firmware, without a manually supplied port.</summary>
public static class UsbVerification
{
    public static async Task RunAsync(MainWindow window, DashboardViewModel dashboard, string output)
    {
        Directory.CreateDirectory(output);
        var sensor = dashboard.Sensor;
        await sensor.StartAsync(Path.Combine(output, "first-connection"));
        if (!sensor.IsConnected || sensor.Reading.Sample is null)
            throw new InvalidOperationException("Automatic firmware discovery failed: " + sensor.StatusText);
        string? detectedPort = sensor.Reading.Port;
        var samples = new List<SensorSample>();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (samples.Count < 16 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
            sensor.Refresh();
            if (!sensor.IsConnected) throw new InvalidOperationException("USB connection failed during the verification.");
            if (sensor.Reading.Sample is { } sample && (samples.Count == 0 || sample.Sequence != samples[^1].Sequence))
                samples.Add(sample);
        }
        if (samples.Count < 16) throw new InvalidOperationException("Not enough live sensor samples.");
        var synchronized = await sensor.GetFreshBaselineAsync();
        if (synchronized.Sample is null || synchronized.SampleReceivedAtSeconds <= 0 || !synchronized.IsConnected)
            throw new InvalidOperationException("The command counter boundary was not confirmed.");
        if (dashboard.SpeedKmh is not null || dashboard.DistanceText != "—" || dashboard.CaloriesText != "—" || dashboard.ElapsedText != "—")
            throw new InvalidOperationException("Uncalibrated real pulses must not generate invented physical metrics.");
        window.UpdateLayout();
        if (window.SensorCounterLabel.Text != sensor.PulseText || !window.SensorCounterLabel.IsVisible)
            throw new InvalidOperationException("The live pulse counter is not visible or its binding failed.");
        await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "usb-connected.png"));
        long resetBaseline = sensor.Reading.Pulses;
        dashboard.ResetCommand.Execute(null);
        if (sensor.PulseCount != 0) throw new InvalidOperationException("The local counter reset failed.");
        await sensor.StopAsync();
        if (sensor.IsConnected) throw new InvalidOperationException("Disconnect did not release the connection.");
        string actionsPath = Path.Combine(output, "first-connection", detectedPort + "-actions.jsonl");
        bool resetRecorded = File.ReadLines(actionsPath).Any(line =>
        {
            using var action = JsonDocument.Parse(line);
            return action.RootElement.GetProperty("Action").GetString() == "CounterReset" &&
                action.RootElement.GetProperty("BaselineReceivedPulses").GetInt64() == resetBaseline;
        });
        if (!resetRecorded) throw new InvalidOperationException("The counter reset baseline was not saved.");
        await sensor.StartAsync(Path.Combine(output, "second-connection"));
        if (!sensor.IsConnected) throw new InvalidOperationException("Automatic reconnect failed after releasing the port.");
        window.Width = 700;
        window.Height = 540;
        await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "usb-compact.png"));
        await sensor.StopAsync();
        await File.WriteAllTextAsync(Path.Combine(output, "usb-verification.json"), JsonSerializer.Serialize(new
        {
            Status = "PASS_USB_APP", Source = "USB_SERIAL", ManualPortSelection = false,
            DetectedPort = detectedPort, Firmware = "NessBikeSensor", Samples = samples,
            ContactTiming = sensor.Reading.Contact,
            ObservedPulseDelta = SensorCounter.Delta(samples[^1].TotalPulses, samples[0].TotalPulses),
            FirmwareIdentityAndFreshChallenge = true, CounterBindingVisible = true,
            LocalReset = true, ResetBaselineRecorded = resetRecorded,
            FreshCommandBoundary = true, BoundaryDeviceCount = synchronized.Sample.TotalPulses,
            PortReleasedAndReopened = true, ClosedAtEnd = !sensor.IsConnected,
            RealMetricsRemainUnavailable = true, PhysicalTurnsCalibration = "NOT_CALIBRATED", Utc = DateTime.UtcNow
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
