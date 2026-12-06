using NessBike.App.Infrastructure.Arduino;
using NessBike.App.Infrastructure.Storage;
using NessBike.App.ViewModels;

namespace NessBike.App.Tests;

public sealed class DemoModeTests
{
    [Fact]
    public async Task TheSameCommandSwitchesModesUpdatesItsLabelAndRestartsUsbDiscovery()
    {
        int scans = 0;
        var labels = new List<string>();
        var sensor = new UsbSensorViewModel(new ArduinoConnection(), () => { scans++; return []; },
            (_, _) => Task.CompletedTask, TimeProvider.System);
        var dashboard = new DashboardViewModel(null, sensor, CalibrationStore.CreateDefault());
        dashboard.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DashboardViewModel.DemoButtonText)) labels.Add(dashboard.DemoButtonText);
        };
        try
        {
            Assert.Equal("View demo", dashboard.DemoButtonText);
            await dashboard.ToggleDemoCommand.ExecuteAsync(null);
            Assert.True(dashboard.IsPreview);
            Assert.Equal("Use my bike", dashboard.DemoButtonText);
            Assert.Equal(0, scans);
            await dashboard.ToggleDemoCommand.ExecuteAsync(null);
            Assert.False(dashboard.IsPreview);
            Assert.Equal("View demo", dashboard.DemoButtonText);
            Assert.Equal(1, scans);
            Assert.Equal(new[] { "Use my bike", "View demo" }, labels);
        }
        finally { await dashboard.CloseAsync(); }
    }
}
