using System.IO;
using NessBike.App.Infrastructure.Arduino;
using NessBike.App.ViewModels;

namespace NessBike.App.Tests;

public sealed class UsbDiscoveryTests
{
    [Fact]
    public async Task AnUnchangedPortIsRetriedAfterTwoSecondsWhenTheFirstAttemptFails()
    {
        int attempts = 0;
        var clock = new DiscoveryClock();
        var model = new UsbSensorViewModel(new ArduinoConnection(), () => ["COM42"], (_, _) =>
        { attempts++; return Task.FromException(new IOException("Driver is still initializing.")); }, clock);
        try
        {
            await model.StartAsync();
            Assert.Equal(1, attempts);
            clock.Advance(1999);
            await model.PollAsync();
            Assert.Equal(1, attempts);
            clock.Advance(1);
            await model.PollAsync();
            Assert.Equal(2, attempts);
            clock.Advance(2000);
            await model.PollAsync();
            Assert.Equal(3, attempts);
        }
        finally { await model.CloseAsync(); }
    }

    [Fact]
    public async Task ADeviceConnectedAfterStartupIsDiscoveredWithoutManualAction()
    {
        string[] candidates = [];
        int attempts = 0;
        var clock = new DiscoveryClock();
        var model = new UsbSensorViewModel(new ArduinoConnection(), () => candidates, (_, _) =>
        { attempts++; return Task.FromException(new IOException("Not ready yet.")); }, clock);
        try
        {
            await model.StartAsync();
            Assert.Equal(0, attempts);
            candidates = ["COM42"];
            clock.Advance(2000);
            await model.PollAsync();
            Assert.Equal(1, attempts);
        }
        finally { await model.CloseAsync(); }
    }

    [Fact]
    public async Task DiscoveryAttemptsNeverOverlapAndStoppingDisablesRetries()
    {
        int attempts = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = new DiscoveryClock();
        var model = new UsbSensorViewModel(new ArduinoConnection(), () => ["COM42"], (_, _) =>
        { attempts++; entered.TrySetResult(); return pending.Task; }, clock);
        try
        {
            var starting = model.StartAsync();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(10000);
            await model.PollAsync();
            Assert.Equal(1, attempts);
            pending.SetException(new IOException("Not ready."));
            await starting;
            await model.StopAsync();
            clock.Advance(10000);
            await model.PollAsync();
            Assert.Equal(1, attempts);
        }
        finally { pending.TrySetResult(); await model.CloseAsync(); }
    }

    [Fact]
    public async Task AStalledDriverCannotKeepApplicationShutdownPendingIndefinitely()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = new UsbSensorViewModel(new ArduinoConnection(), () => [], (_, _) => Task.CompletedTask,
            TimeProvider.System, () => pending.Task);
        try
        {
            await model.CloseAsync().WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal("USB shutdown timed out.", model.StatusText);
        }
        finally { pending.TrySetResult(); }
    }

    private sealed class DiscoveryClock : TimeProvider
    {
        private long milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => milliseconds;
        public void Advance(long value) => milliseconds += value;
    }
}
