using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;

namespace NessBike.App.Diagnostics;

/// <summary>Verifies first-run calibration and captures the real WPF interface without opening hardware.</summary>
public static class OnboardingVerification
{
    public static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        string profilePath = Path.Combine(output, "fresh-user", "calibration.json");
        bool firstRun = !File.Exists(profilePath);
        if (!firstRun) throw new InvalidOperationException("Use a fresh output directory for first-run verification.");
        var profile = await CalibrationStore.LoadAsync(profilePath);
        var sensor = new UsbSensorViewModel(new ArduinoConnection(), () => [], (_, _) => Task.CompletedTask, TimeProvider.System);
        var dashboard = new DashboardViewModel(null, sensor, profile,
            showCalibrationTip: firstRun, saveCalibration: value => CalibrationStore.SaveAsync(value, profilePath));
        var window = new MainWindow(dashboard);
        window.Show();
        try
        {
            await Task.Delay(200);
            if (!dashboard.ShowCalibrationTip || !dashboard.HasCalibration || dashboard.ShowPulseCounter ||
                dashboard.SpeedKmh != 0 || dashboard.DistanceText != "0.000" || dashboard.CaloriesText != "0.00")
                throw new InvalidOperationException("First use did not initialize default metrics and the calibration tip.");
            await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "calibration-first-run.png"));
            dashboard.DismissCalibrationTipCommand.Execute(null);
            await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "dashboard-default.png"));
            dashboard.ToggleSettingsCommand.Execute(null);
            await Task.Delay(100);
            if (Descendants(window.SettingsOverlay).OfType<Expander>().Any(e => e.Header?.ToString() == "Audio diagnostics"))
                throw new InvalidOperationException("Audio diagnostics remain in Settings.");
            await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "settings.png"));
            dashboard.OpenCalibrationCommand.Execute(null);
            await Task.Delay(100);
            if (!dashboard.IsCalibrationOpen || dashboard.IsSettingsOpen || dashboard.ShowCalibrationTip)
                throw new InvalidOperationException("Calibration and Settings overlays are not mutually exclusive.");
            await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "calibration.png"));
            await CaptureReferenceFactorsAsync(window, output);
            await VerifyProfileSaveAsync(dashboard, profilePath);
            if (dashboard.IsCalibrationOpen || !dashboard.HasCalibration)
                throw new InvalidOperationException("The new profile was not applied to the dashboard.");
            await VerifyDemoToggleAsync(window, dashboard, output);
            window.Width = 700;
            window.Height = 540;
            dashboard.OpenCalibrationCommand.Execute(null);
            await Task.Delay(100);
            await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "calibration-compact.png"));
            var saveButton = Descendants(window.CalibrationOverlay).OfType<Button>()
                .Single(b => b.Content?.ToString() == "Save and apply");
            var restoreButton = Descendants(window.CalibrationOverlay).OfType<Button>()
                .Single(b => b.Content?.ToString() == "Restore to defaults");
            if (!saveButton.IsVisible || !restoreButton.IsVisible || restoreButton.ActualHeight < 20)
                throw new InvalidOperationException("Calibration actions are not visible in the compact window.");
            var reopened = await CalibrationStore.LoadAsync(profilePath);
            if (!File.Exists(profilePath) || reopened.IsDefault)
                throw new InvalidOperationException("The customized profile did not survive a reload.");
            await File.WriteAllTextAsync(Path.Combine(output, "onboarding-verification.json"), JsonSerializer.Serialize(new
            {
                Status = "PASS_ONBOARDING", DefaultCreated = true, DefaultMetricsAvailable = true,
                FirstRunTip = true, ReturningUserTip = false, AudioDiagnosticsRemoved = true,
                ConsoleCalculator = true, SavedAndApplied = true, CustomProfilePreserved = true,
                CompactCalibrationActionsVisible = true, DemoButtonToggles = true, HardwareOpened = false, Utc = DateTime.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { await dashboard.CloseAsync(); }
    }

    private static async Task VerifyDemoToggleAsync(MainWindow window, DashboardViewModel dashboard, string output)
    {
        await dashboard.ToggleDemoCommand.ExecuteAsync(null);
        await Task.Delay(1800);
        if (!dashboard.IsPreview || dashboard.SpeedKmh is not > 0)
            throw new InvalidOperationException("The demo toggle did not start the demonstration.");
        await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "dashboard-demo.png"));
        dashboard.ToggleSettingsCommand.Execute(null);
        await Task.Delay(100);
        var button = Descendants(window.SettingsOverlay).OfType<Button>()
            .Single(candidate => System.Windows.Automation.AutomationProperties.GetAutomationId(candidate) == "DemoModeToggle");
        if (button.Content?.ToString() != "Use my bike")
            throw new InvalidOperationException("The single demo button did not offer the bike action.");
        await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "settings-demo.png"));
        await dashboard.ToggleDemoCommand.ExecuteAsync(null);
        await Task.Delay(100);
        if (dashboard.IsPreview || button.Content?.ToString() != "View demo")
            throw new InvalidOperationException("The same button did not return to bike mode and update its label.");
        dashboard.ClosePanelsCommand.Execute(null);
    }

    private static async Task CaptureReferenceFactorsAsync(MainWindow window, string output)
    {
        var factors = Descendants(window.CalibrationOverlay).OfType<Expander>()
            .Single(expander => expander.Header?.ToString() == "Reference factors");
        var scroll = Descendants(window.CalibrationOverlay).OfType<ScrollViewer>().First();
        factors.IsExpanded = true;
        window.UpdateLayout();
        scroll.ScrollToEnd();
        await Task.Delay(500);
        await SoftwareVerification.SaveWindowAsync(window, Path.Combine(output, "calibration-factors.png"));
        factors.IsExpanded = false;
        scroll.ScrollToTop();
    }

    private static async Task VerifyProfileSaveAsync(DashboardViewModel dashboard, string path)
    {
        var editor = dashboard.Calibration;
        editor.ConsoleRevolutions = "100";
        editor.ConsolePulses = "200";
        editor.ConsoleKilometres = "0.36";
        editor.ConsoleCalories = "8.9";
        editor.CalculateFactorsCommand.Execute(null);
        await editor.SaveCommand.ExecuteAsync(null);
        if (editor.ErrorText.Length != 0) throw new InvalidOperationException(editor.ErrorText);
        var saved = await CalibrationStore.LoadAsync(path);
        if (saved.IsDefault || saved.Profile.MetresPerEvent != 1.8 || saved.Profile.KilocaloriesPerEvent != 0.0445)
            throw new InvalidOperationException("Console measurements were not calculated and saved correctly.");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
