namespace NessBike.Core.Calibration;

/// <summary>Explicit independent scale factors; absence means unavailable, never an invented zero.</summary>
public sealed record BikeCalibrationProfile
{
    public string Name { get; init; } = "Not calibrated";
    public string Evidence { get; init; } = "No physical calibration";
    public double? MetresPerEvent { get; init; }
    public double? KilocaloriesPerEvent { get; init; }
    public double? EventsPerCrankRevolution { get; init; }
    public bool CrankMotionConfirmed { get; init; }

    public void Validate()
    {
        ValidateFactor(MetresPerEvent, nameof(MetresPerEvent));
        ValidateFactor(KilocaloriesPerEvent, nameof(KilocaloriesPerEvent));
        ValidateFactor(EventsPerCrankRevolution, nameof(EventsPerCrankRevolution));
    }

    private static void ValidateFactor(double? value, string name)
    {
        if (value is { } number && (!double.IsFinite(number) || number <= 0))
            throw new ArgumentOutOfRangeException(name, "A factor must be finite and positive, or absent.");
    }

    /// <summary>Normalizes separate console and sensor trials; simultaneous wiring is not required.</summary>
    public static BikeCalibrationProfile FromSeparateTrials(double consoleTurns, double consoleKilometres,
        double sensorTurns, long acceptedEvents, double? consoleKilocalories, string evidence)
    {
        if (!double.IsFinite(consoleTurns) || consoleTurns <= 0 || !double.IsFinite(sensorTurns) || sensorTurns <= 0 || acceptedEvents <= 0)
            throw new ArgumentOutOfRangeException(nameof(consoleTurns));
        var eventsPerTurn = acceptedEvents / sensorTurns;
        var profile = new BikeCalibrationProfile
        {
            Name = "Separate calibration measurements", Evidence = evidence,
            MetresPerEvent = consoleKilometres * 1000 / consoleTurns / eventsPerTurn,
            EventsPerCrankRevolution = eventsPerTurn,
            KilocaloriesPerEvent = consoleKilocalories / consoleTurns / eventsPerTurn
        };
        profile.Validate();
        return profile;
    }
}
