using System.Globalization;

namespace NessBike.Core.Sensors;

/// <summary>An NB1 sensor sample. All device counters wrap modulo 2^32.</summary>
public sealed record SensorSample(uint Sequence, uint UptimeMs, uint TotalPulses,
    int InputLevel, uint LastPulseUs)
{
    /// <summary>Parses the exact ASCII wire format, independently of the user's culture.</summary>
    public static SensorSample Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Length > 96) throw new FormatException("Sensor frame is too long.");
        string[] fields = line.Split(',');
        if (fields.Length != 7 || fields[0] != "NB1" || fields[1] != "SAMPLE")
            throw new FormatException("Expected an NB1 SAMPLE frame.");

        var values = new uint[5];
        for (int i = 0; i < values.Length; i++)
        {
            if (!uint.TryParse(fields[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out values[i]))
                throw new FormatException("Invalid unsigned sensor field.");
        }
        if (values[3] > 1) throw new FormatException("Digital input must be zero or one.");
        return new(values[0], values[1], values[2], (int)values[3], values[4]);
    }
}
