using NessBike.Core.Sessions;

namespace NessBike.App.Infrastructure.Storage;

/// <summary>A durable workout snapshot with its original calibration and stable identity.</summary>
public sealed record WorkoutRecord(string SessionId, DateTimeOffset? StartedAtUtc,
    DateTimeOffset SavedAtUtc, string Source, StoredBikeCalibration Calibration,
    TelemetrySnapshot Telemetry, bool Recovered = false);

/// <summary>Reports how many interrupted workouts were recovered or could not be read.</summary>
public sealed record WorkoutRecoveryResult(int RecoveredCount, int FailedCount)
{
    public string Message
    {
        get
        {
            string recovered = RecoveredCount > 0
                ? $"Recovered {RecoveredCount} interrupted {(RecoveredCount == 1 ? "workout" : "workouts")}. " : "";
            if (FailedCount > 0)
                return recovered + "Some interrupted files could not be recovered; they were kept on this PC. Check folder permissions.";
            return RecoveredCount > 0 ? recovered + "Open saved workouts to view the results." : "";
        }
    }
}
