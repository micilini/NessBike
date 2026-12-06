using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;

namespace NessBike.App.Diagnostics;

/// <summary>Exercises real window closure with a synchronously blocked USB driver, without opening hardware.</summary>
public static class ClosingVerification
{
    public static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        await VerifyWindowAsync(output, altF4: false, letDriverTimeOut: false);
        await VerifyWindowAsync(output, altF4: true, letDriverTimeOut: false);
        await VerifyWindowAsync(output, altF4: false, letDriverTimeOut: true);
        await File.WriteAllTextAsync(Path.Combine(output, "closing-verification.json"), JsonSerializer.Serialize(new
        {
            Status = "PASS_CLOSING", WindowClose = true, AltF4 = true, RepeatedRequestsCoalesced = true,
            DispatcherResponsive = true, SynchronousDriverCleanupInBackground = true, UsbDeadlineSeconds = 2,
            HardwareOpened = false, Utc = DateTime.UtcNow
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task VerifyWindowAsync(string output, bool altF4, bool letDriverTimeOut)
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int disconnects = 0;
        var sensor = new UsbSensorViewModel(new ArduinoConnection(), () => [], (_, _) => Task.CompletedTask,
            TimeProvider.System, () =>
            {
                Interlocked.Increment(ref disconnects);
                entered.TrySetResult();
                try { release.Wait(); return Task.CompletedTask; }
                finally { ended.TrySetResult(); }
            });
        var dashboard = new DashboardViewModel(null, sensor, CalibrationStore.CreateDefault());
        var window = new MainWindow(dashboard);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        window.Activate();
        await Task.Delay(200);
        var elapsed = Stopwatch.StartNew();
        try
        {
            if (altF4) System.Windows.Forms.SendKeys.SendWait("%{F4}");
            else window.Close();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Input);
            if (!window.IsEnabled || !dashboard.IsClosing || !window.ClosingOverlay.IsVisible || closed.Task.IsCompleted)
                throw new InvalidOperationException("The window did not remain responsive while waiting for USB cleanup.");
            window.Close();
            window.Close();
            if (closed.Task.IsCompleted || disconnects != 1)
                throw new InvalidOperationException("Repeated close requests bypassed the pending cleanup.");
            if (!altF4 && !letDriverTimeOut)
                await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "closing.png"));
            if (!letDriverTimeOut) release.Set();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (disconnects != 1 || dashboard.HasClosingError || elapsed.Elapsed > TimeSpan.FromSeconds(4))
                throw new InvalidOperationException("Closing exceeded its driver deadline or ran cleanup more than once.");
            if (letDriverTimeOut && sensor.StatusText != "USB shutdown timed out.")
                throw new InvalidOperationException("A blocked driver did not trigger the USB deadline.");
        }
        finally
        {
            release.Set();
            await dashboard.CloseAsync();
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (window.IsVisible) window.Close();
        }
    }
}
