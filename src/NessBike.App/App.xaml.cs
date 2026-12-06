using System.Windows;
using NessBike.App.Infrastructure.Audio;
using NessBike.App.ViewModels;
using NessBike.App.Diagnostics;
using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using System.Globalization;
using System.Threading;
using System.Windows.Markup;
namespace NessBike.App;
public partial class App : Application
{
    private readonly Mutex instanceMutex = new(initiallyOwned: false, name: @"Local\MICILINI.NessBike");
    private bool ownsInstanceMutex;

    public App()
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        try
        {
            ownsInstanceMutex = instanceMutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // WaitOne grants ownership when the previous owner terminated unexpectedly.
            ownsInstanceMutex = true;
        }
        if (!ownsInstanceMutex)
        {
            Shutdown(0);
            return;
        }

        base.OnStartup(e);
        if (e.Args.Length == 2 && e.Args[0] is "--inventory" or "--inventory-all")
        {
            try
            {
                string path = Path.GetFullPath(e.Args[1]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                object inventory = e.Args[0] == "--inventory-all"
                    ? new { Utc = DateTime.UtcNow, Capture = DiagnosticCapture.Enumerate(), Render = DiagnosticCapture.Enumerate(DataFlow.Render) }
                    : DiagnosticCapture.Enumerate();
                await File.WriteAllTextAsync(path, JsonSerializer.Serialize(inventory, new JsonSerializerOptions { WriteIndented = true }));
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }
        StoredBikeCalibration? calibration = null;
        string? calibrationError = null;
        if (e.Args.Length == 0)
        {
            try { calibration = await CalibrationStore.LoadAsync(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            { calibrationError = "Calibration unavailable. Check your profile before starting."; }
        }
        var vm = new DashboardViewModel(new DiagnosticViewModel(new DiagnosticCapture()),
            new UsbSensorViewModel(new ArduinoConnection()), calibration, calibrationError);
        var window = new MainWindow(vm);
        window.Show();
        if (e.Args.Length == 0) await vm.Sensor.StartAsync();
        if (e.Args.Length == 2 && e.Args[0] == "--verify-usb")
        {
            try { await UsbVerification.RunAsync(window, vm, e.Args[1]); Shutdown(0); }
            catch (Exception ex)
            {
                await vm.Sensor.StopAsync();
                Directory.CreateDirectory(e.Args[1]);
                await File.WriteAllTextAsync(Path.Combine(e.Args[1], "failure.txt"), ex.ToString());
                Shutdown(1);
            }
            return;
        }
        if (e.Args.Length == 2 && e.Args[0] == "--capture-diagnostic")
        {
            await TimedCapture.RunAsync(window, vm, e.Args[1]);
            return;
        }
        if (e.Args.Length == 2 && e.Args[0] == "--verify-software")
        {
            try { await SoftwareVerification.RunAsync(window, vm, e.Args[1]); Shutdown(0); }
            catch (Exception ex)
            {
                Directory.CreateDirectory(e.Args[1]);
                await File.WriteAllTextAsync(Path.Combine(e.Args[1], "failure.txt"), ex.ToString());
                Shutdown(1);
            }
        }
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (ownsInstanceMutex)
            {
                instanceMutex.ReleaseMutex();
                ownsInstanceMutex = false;
            }
        }
        finally
        {
            instanceMutex.Dispose();
            base.OnExit(e);
        }
    }
}
