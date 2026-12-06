namespace NessBike.Core.Sensors;

/// <summary>Counts received pulses from a fresh baseline, rejecting discontinuities.</summary>
public sealed class SensorCounter
{
    private SensorSample? previous;

    /// <summary>Received increments since the first sample, never an assumed number of turns.</summary>
    public long Pulses { get; private set; }

    /// <summary>Accepts only consecutive samples consistent with firmware's 5 ms edge window.</summary>
    public void Accept(SensorSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (previous is null) { previous = sample; return; }

        uint elapsed = Delta(sample.UptimeMs, previous.UptimeMs);
        uint pulses = Delta(sample.TotalPulses, previous.TotalPulses);
        if (Delta(sample.Sequence, previous.Sequence) != 1 || elapsed is 0 or > 2000)
            throw new InvalidOperationException("Sensor sequence or clock is discontinuous; reconnect to establish a new baseline.");
        if (pulses > (elapsed + 4) / 5 + 1)
            throw new InvalidOperationException("Sensor count is incompatible with the configured edge window.");
        if (pulses == 0 && sample.LastPulseUs != previous.LastPulseUs)
            throw new InvalidOperationException("Last pulse changed without a count increment.");

        Pulses = checked(Pulses + pulses);
        previous = sample;
    }

    /// <summary>Computes elapsed ticks or counter increments across one unsigned wrap.</summary>
    public static uint Delta(uint current, uint previous) => unchecked(current - previous);
}
