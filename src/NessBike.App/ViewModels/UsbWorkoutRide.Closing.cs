using NessBike.Core.Sessions;

namespace NessBike.App.ViewModels;

public sealed partial class UsbWorkoutRide
{
    private Task? closingTask;

    internal void CancelPendingCommands()
    {
        if (closingRequested) return;
        closingRequested = true;
        commandCancellation.Cancel();
    }

    /// <summary>Shares the final save across close requests and permits retry after a storage failure.</summary>
    public Task CloseAsync()
    {
        if (closingTask is null || closingTask.IsFaulted || closingTask.IsCanceled) closingTask = CloseCoreAsync();
        return closingTask;
    }

    private async Task CloseCoreAsync()
    {
        if (!closed)
        {
            CancelPendingCommands();
            sensor.ResumeSampleDelivery();
            closed = true;
            sensor.SampleReceived -= Observe;
            sensor.SamplesLost -= CaptureLost;
            sensor.ConnectionLost -= CaptureLost;
            if (State is not (WorkoutState.Ready or WorkoutState.Finished)) session.End(Now);
        }
        if (State != WorkoutState.Finished || SavedPath is not null || Read().Events == 0) return;
        try
        {
            saving = journal.FinishAsync(Calibration, Read(), startedAt);
            SavedPath = await saving;
            Error = null;
        }
        catch
        {
            saving = null;
            throw;
        }
    }
}
