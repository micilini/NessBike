using System.Windows;
using NessBike.App.ViewModels;
using NessBike.App.Diagnostics;
using System.IO;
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
        if (!TryAcquireInstance())
        {
            Shutdown(0);
            return;
        }

        base.OnStartup(e);
        if (await TryRunInventoryAsync(e.Args)) return;
        if (await TryRunClosingChecksAsync(e.Args)) return;
        if (e.Args.Length == 2 && e.Args[0] == "--verify-onboarding")
        {
            try { await OnboardingVerification.RunAsync(e.Args[1]); Shutdown(0); }
            catch (Exception ex)
            {
                Directory.CreateDirectory(e.Args[1]);
                await File.WriteAllTextAsync(Path.Combine(e.Args[1], "failure.txt"), ex.ToString());
                Shutdown(1);
            }
            return;
        }
        var vm = await CreateDashboardAsync(e.Args.Length == 0);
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
