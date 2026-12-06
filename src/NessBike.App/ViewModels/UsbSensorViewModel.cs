using System.Globalization;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NessBike.App.Infrastructure.Arduino;

namespace NessBike.App.ViewModels;

/// <summary>Retries USB discovery every two seconds and delivers confirmed sensor samples.</summary>
public partial class UsbSensorViewModel : ObservableObject
{
    private readonly ArduinoConnection connection;
    private readonly DispatcherTimer timer;
    private readonly Func<string[]> findCandidates;
    private readonly Func<string[], string?, Task> connect;
    private readonly Func<Task> disconnect;
    private readonly TimeProvider clock;
    private bool automatic, discovering, closed;
    private Task? closingTask;
    private Task? disconnectingTask;
    private double nextDiscovery;
    private long offset, previousPulses;
    private double lastMovement = double.NegativeInfinity;
    private bool sampleDeliveryPaused;
    public event Action<ArduinoReading>? SampleReceived;
    public event Action? SamplesLost;
    public event Action? ConnectionLost;
    [ObservableProperty] private bool isConnected;
    [ObservableProperty] private bool isConnecting;
    [ObservableProperty] private bool hasReading;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PulseText))] private long pulseCount;
    [ObservableProperty] private string statusText = "Waiting for Arduino over USB";

    public string PulseText => PulseCount.ToString("N0", CultureInfo.GetCultureInfo("en-US")) + " pulses";
    public ArduinoReading Reading => connection.Latest;
    private double Now => clock.GetTimestamp() / (double)clock.TimestampFrequency;

    public UsbSensorViewModel(ArduinoConnection connection)
        : this(connection, ArduinoDiscovery.FindCandidates, connection.ConnectAsync, TimeProvider.System) { }

    internal UsbSensorViewModel(ArduinoConnection connection, Func<string[]> findCandidates,
        Func<string[], string?, Task> connect, TimeProvider clock, Func<Task>? disconnect = null)
    {
        this.connection = connection;
        this.findCandidates = findCandidates;
        this.connect = connect;
        this.clock = clock;
        this.disconnect = disconnect ?? connection.DisconnectAsync;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += async (_, _) => await PollAsync();
    }

    internal async Task PollAsync()
    {
        if (closed) return;
        Refresh();
        if (!automatic || IsConnected || IsConnecting || discovering || Now < nextDiscovery) return;
        await DiscoverAsync();
    }

    /// <summary>Starts discovery without a port selection, including retries while a USB driver becomes ready.</summary>
    public async Task StartAsync(string? evidenceRoot = null)
    {
        if (closed) return;
        automatic = true;
        timer.Start();
        await DiscoverAsync(evidenceRoot);
    }

    private async Task DiscoverAsync(string? evidenceRoot = null)
    {
        if (closed || discovering || IsConnecting || IsConnected) return;
        discovering = true;
        try
        {
            string[] candidates = await Task.Run(findCandidates);
            if (closed || !automatic) return;
            if (candidates.Length == 0) { StatusText = "Waiting for Arduino over USB"; return; }

            IsConnecting = true;
            StatusText = "Recognizing your bike…";
            HasReading = false;
            offset = previousPulses = PulseCount = 0;
            lastMovement = double.NegativeInfinity;
            await connect(candidates, evidenceRoot);
            if (!closed) Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException or ArgumentException)
        { StatusText = "Could not detect the bike. Check USB and try again."; }
        catch (OperationCanceledException) { StatusText = "Reading stopped"; }
        finally { IsConnecting = false; discovering = false; nextDiscovery = Now + 2; }
    }

    public void Refresh()
    {
        if (!sampleDeliveryPaused)
        {
            var batch = connection.DrainSamples();
            if (batch.HasGap) SamplesLost?.Invoke();
            foreach (var frame in batch.Frames) SampleReceived?.Invoke(frame);
        }
        var reading = connection.Latest;
        bool wasConnected = IsConnected;
        IsConnected = reading.IsConnected;
        if (wasConnected && !IsConnected) ConnectionLost?.Invoke();
        if (reading.Sample is not null)
        {
            HasReading = true;
            if (reading.Pulses > previousPulses) lastMovement = Now;
            previousPulses = reading.Pulses;
            PulseCount = Math.Max(0, reading.Pulses - offset);
        }
        if (IsConnected)
            StatusText = Now - lastMovement < 3 ? "Receiving bike pulses" : "Bike connected · waiting for pedaling";
        else if (reading.Error is not null && !IsConnecting)
            StatusText = "Reading interrupted. Check USB and reconnect the bike.";
    }

    /// <summary>Resets only the received counter on screen; the firmware and its evidence are untouched.</summary>
    public void ResetCounter()
    {
        offset = connection.Latest.Pulses;
        connection.RecordCounterReset(offset);
        PulseCount = 0;
    }

    public async Task StopAsync()
    {
        automatic = false;
        timer.Stop();
        await DisconnectInBackgroundAsync();
        Refresh();
        StatusText = "Reading stopped";
    }

    /// <summary>Stops discovery immediately while retaining the final queued samples for workout saving.</summary>
    public void BeginClosing()
    {
        closed = true;
        automatic = false;
        timer.Stop();
    }

    /// <summary>Coalesces close requests and keeps even synchronous USB cancellation off the UI thread.</summary>
    public Task CloseAsync() => closingTask ??= CloseCoreAsync();

    private async Task CloseCoreAsync()
    {
        BeginClosing();
        try { await DisconnectInBackgroundAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (TimeoutException)
        {
            StatusText = "USB shutdown timed out.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
        { StatusText = "USB reading stopped."; }
        finally { IsConnected = IsConnecting = false; }
    }

    private Task DisconnectInBackgroundAsync()
    {
        if (disconnectingTask is null || disconnectingTask.IsCompleted) disconnectingTask = Task.Run(disconnect);
        return disconnectingTask;
    }

    public void SuspendSampleDelivery() => sampleDeliveryPaused = true;
    public void ResumeSampleDelivery() { sampleDeliveryPaused = false; Refresh(); }
    public ArduinoFrameBatch TakePendingSamples() => connection.DrainSamples();
    public Task<ArduinoReading> GetFreshBaselineAsync(CancellationToken cancellationToken = default) => connection.GetFreshBaselineAsync(cancellationToken);
    public void RecordWorkoutAction(string action, double now) => connection.RecordWorkoutAction(action, now);
}
