using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Audio;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;

namespace NessBike.App;

public partial class App
{
    private bool TryAcquireInstance()
    {
        try { ownsInstanceMutex = instanceMutex.WaitOne(0); }
        catch (AbandonedMutexException)
        {
            // WaitOne grants ownership when the previous owner terminated unexpectedly.
            ownsInstanceMutex = true;
        }
        return ownsInstanceMutex;
    }

    private async Task<bool> TryRunInventoryAsync(string[] arguments)
    {
        if (arguments.Length != 2 || arguments[0] is not ("--inventory" or "--inventory-all")) return false;
        try
        {
            string path = Path.GetFullPath(arguments[1]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            object inventory = arguments[0] == "--inventory-all"
                ? new { Utc = DateTime.UtcNow, Capture = DiagnosticCapture.Enumerate(), Render = DiagnosticCapture.Enumerate(DataFlow.Render) }
                : DiagnosticCapture.Enumerate();
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(inventory, new JsonSerializerOptions { WriteIndented = true }));
            Shutdown(0);
        }
        catch { Shutdown(1); }
        return true;
    }

    private static async Task<DashboardViewModel> CreateDashboardAsync(bool normalStartup)
    {
        StoredBikeCalibration? calibration = null;
        string? calibrationError = null;
        bool showCalibrationTip = false;
        string recoveryMessage = "";
        if (normalStartup)
        {
            try { recoveryMessage = (await new WorkoutStore().RecoverAsync()).Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { recoveryMessage = "Interrupted workout files could not be accessed. They have been kept on this PC; check folder permissions."; }
            showCalibrationTip = !File.Exists(CalibrationStore.ProfilePath);
            try { calibration = await CalibrationStore.LoadAsync(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                calibration = CalibrationStore.CreateDefault();
                showCalibrationTip = true;
                calibrationError = "Your saved calibration could not be loaded. Using the default reference; open Calibration to save a valid profile.";
            }
        }
        return new(null, new UsbSensorViewModel(new ArduinoConnection()), calibration, calibrationError, showCalibrationTip,
            recoveryMessage: recoveryMessage);
    }
}
