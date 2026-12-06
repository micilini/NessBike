using System.Globalization;

namespace NessBike.Core.Sensors;

/// <summary>Durations at the last accepted closing. Zero can mean no prior transition observed.</summary>
public sealed record SensorContactTiming(uint TotalPulses, uint HighBeforeClosingUs,
    uint LowBeforePreviousOpeningUs, uint RejectedFallingEdges)
{
    public static SensorContactTiming Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string[] fields = line.Split(',');
        if (line.Length > 96 || fields.Length != 6 || fields[0] != "NB1" || fields[1] != "CONTACT")
            throw new FormatException("Expected a contact timing frame.");
        var values = new uint[4];
        for (int i = 0; i < values.Length; i++)
            if (!uint.TryParse(fields[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out values[i]))
                throw new FormatException("Invalid contact timing field.");
        return new(values[0], values[1], values[2], values[3]);
    }
}
