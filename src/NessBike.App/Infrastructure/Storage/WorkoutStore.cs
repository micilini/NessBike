using System.IO;
using System.Text.Json;
using NessBike.Core.Sensors;
using NessBike.Core.Sessions;

namespace NessBike.App.Infrastructure.Storage;

/// <summary>Atomically writes checkpoints and final workouts, recovering an interrupted process on startup.</summary>
public sealed class WorkoutStore
{
    private readonly string root;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public WorkoutStore(string? root = null) => this.root = root ?? CalibrationStore.Root;
    public string PendingDirectory => Path.Combine(root, "pending-workouts");
    public string SessionsDirectory => Path.Combine(root, "sessions");

    public static string NewSessionId() => DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ") + "-" + Guid.NewGuid().ToString("N");

    public Task SaveCheckpointAsync(WorkoutRecord record) => WriteAsync(record, PendingPath(record.SessionId));

    public async Task<string> SaveFinalAsync(WorkoutRecord record)
    {
        string path = SessionPath(record.SessionId);
        await WriteAsync(record, path).ConfigureAwait(false);
        await DiscardCheckpointAsync(record.SessionId).ConfigureAwait(false);
        return path;
    }

    public Task DiscardCheckpointAsync(string sessionId) => Task.Run(() =>
    {
        try { File.Delete(PendingPath(sessionId)); }
        catch (DirectoryNotFoundException) { }
    });

    public Task<WorkoutRecoveryResult> RecoverAsync() => Task.Run(RecoverCoreAsync);

    private async Task<WorkoutRecoveryResult> RecoverCoreAsync()
    {
        if (!Directory.Exists(PendingDirectory)) return new(0, 0);
        int recovered = 0, failed = 0;
        foreach (string path in Directory.EnumerateFiles(PendingDirectory, "*.json"))
        {
            try
            {
                var record = JsonSerializer.Deserialize<WorkoutRecord>(await File.ReadAllTextAsync(path).ConfigureAwait(false))
                    ?? throw new InvalidDataException("Empty workout checkpoint.");
                Validate(record);
                if (Path.GetFileNameWithoutExtension(path) != record.SessionId)
                    throw new InvalidDataException("The workout checkpoint identity does not match its filename.");
                if (record.Telemetry.Events > 0 && !File.Exists(SessionPath(record.SessionId)))
                {
                    var restored = record with
                    {
                        SavedAtUtc = DateTimeOffset.UtcNow, Recovered = true,
                        Telemetry = record.Telemetry with { State = WorkoutState.Finished, HasGaps = true, SpeedKmh = 0, CadenceRpm = 0 }
                    };
                    await WriteAsync(restored, SessionPath(record.SessionId)).ConfigureAwait(false);
                    recovered++;
                }
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            { failed++; }
        }
        return new(recovered, failed);
    }

    private string PendingPath(string id) => Path.Combine(PendingDirectory, ValidId(id) + ".json");
    private string SessionPath(string id) => Path.Combine(SessionsDirectory, ValidId(id) + ".json");

    private static string ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 80 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new InvalidDataException("Invalid workout identity.");
        return id;
    }

    private static void Validate(WorkoutRecord record)
    {
        ValidId(record.SessionId);
        if (record.Calibration?.Profile is null || record.Telemetry is null || record.Telemetry.Events < 0 ||
            record.Calibration.SignalDefinition != SensorProtocol.SignalDefinition)
            throw new InvalidDataException("Invalid workout checkpoint.");
        record.Calibration.Profile.Validate();
        if (!double.IsFinite(record.Calibration.AutoPauseAfterSeconds) || record.Calibration.AutoPauseAfterSeconds is < 1 or > 60)
            throw new InvalidDataException("Invalid checkpoint calibration.");
    }

    private static Task WriteAsync(WorkoutRecord record, string path) => Task.Run(async () =>
    {
        Validate(record);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(record, JsonOptions)).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    });
}
