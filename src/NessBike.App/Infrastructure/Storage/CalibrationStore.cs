using System.IO;
using System.Text.Json;
using NessBike.Core.Calibration;
using NessBike.Core.Sensors;
using NessBike.Core.Sessions;

namespace NessBike.App.Infrastructure.Storage;

/// <summary>Measured scale factors and their reference, fixed for the entire workout.</summary>
public sealed record StoredBikeCalibration(BikeCalibrationProfile Profile, double AutoPauseAfterSeconds,
    string SignalDefinition, DateTimeOffset MeasuredAtUtc, string Method);

public static class CalibrationStore
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NessBike");
    public static string ProfilePath => Path.Combine(Root, "calibration.json");

    public static async Task<StoredBikeCalibration?> LoadAsync()
    {
        if (!File.Exists(ProfilePath)) return null;
        var value = JsonSerializer.Deserialize<StoredBikeCalibration>(await File.ReadAllTextAsync(ProfilePath))
            ?? throw new InvalidDataException("Empty calibration.");
        if (value.Profile is null) throw new InvalidDataException("Missing calibration profile.");
        value.Profile.Validate();
        if (value.SignalDefinition != SensorProtocol.SignalDefinition ||
            !double.IsFinite(value.AutoPauseAfterSeconds) || value.AutoPauseAfterSeconds is < 1 or > 60)
            throw new InvalidDataException("The calibration does not match the current bike signal.");
        return value;
    }

    public static async Task<string> SaveWorkoutAsync(StoredBikeCalibration calibration,
        TelemetrySnapshot snapshot, DateTimeOffset? startedAt)
    {
        string folder = Path.Combine(Root, "sessions");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ") + "-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
        {
            StartedAtUtc = startedAt, SavedAtUtc = DateTimeOffset.UtcNow,
            Source = "USB_SERIAL", Calibration = calibration, Telemetry = snapshot
        }, new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }
}
