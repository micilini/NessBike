using System.IO;
using System.Text.Json;
using NessBike.Core.Calibration;
using NessBike.Core.Sensors;
using NessBike.Core.Sessions;

namespace NessBike.App.Infrastructure.Storage;

/// <summary>Scale factors and their provenance, fixed for the entire workout.</summary>
public sealed record StoredBikeCalibration(BikeCalibrationProfile Profile, double AutoPauseAfterSeconds,
    string SignalDefinition, DateTimeOffset MeasuredAtUtc, string Method)
{
    public bool IsDefault { get; init; }
}

public static class CalibrationStore
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NessBike");
    public static string ProfilePath => Path.Combine(Root, "calibration.json");

    /// <summary>Loads the user's profile, installing the bundled reference on first use.</summary>
    public static Task<StoredBikeCalibration> LoadAsync() => LoadAsync(ProfilePath);

    internal static async Task<StoredBikeCalibration> LoadAsync(string path)
    {
        if (!File.Exists(path))
        {
            try { await WriteAsync(CreateDefault(), path, overwrite: false); }
            catch (IOException) when (File.Exists(path)) { }
        }
        var value = JsonSerializer.Deserialize<StoredBikeCalibration>(await File.ReadAllTextAsync(path))
            ?? throw new InvalidDataException("Empty calibration.");
        Validate(value);
        return value;
    }

    /// <summary>Reads the starter reference embedded in the executable, without accessing user files.</summary>
    public static StoredBikeCalibration CreateDefault()
    {
        using var stream = typeof(CalibrationStore).Assembly.GetManifestResourceStream("NessBike.DefaultCalibration.json")
            ?? throw new InvalidDataException("The bundled calibration is missing.");
        var value = JsonSerializer.Deserialize<StoredBikeCalibration>(stream)
            ?? throw new InvalidDataException("The bundled calibration is empty.");
        Validate(value);
        return value;
    }

    /// <summary>Atomically saves a validated profile for future application launches.</summary>
    public static Task SaveAsync(StoredBikeCalibration value) => SaveAsync(value, ProfilePath);

    internal static Task SaveAsync(StoredBikeCalibration value, string path) => WriteAsync(value, path, overwrite: true);

    private static void Validate(StoredBikeCalibration value)
    {
        if (value.Profile is null) throw new InvalidDataException("Missing calibration profile.");
        value.Profile.Validate();
        if (value.SignalDefinition != SensorProtocol.SignalDefinition ||
            !double.IsFinite(value.AutoPauseAfterSeconds) || value.AutoPauseAfterSeconds is < 1 or > 60)
            throw new InvalidDataException("The calibration does not match the current bike signal.");
    }

    private static async Task WriteAsync(StoredBikeCalibration value, string path, bool overwrite)
    {
        Validate(value);
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(value,
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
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
