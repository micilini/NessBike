namespace NessBike.Core.Sensors;

/// <summary>Recognizes our running firmware with an identity, a fresh challenge and ordered samples.</summary>
public sealed class SensorProtocol
{
    public const string SignalDefinition = "D2/INPUT_PULLUP/FALLING/open>=5000us/fallGap>=5000us";
    public const string Info = "NB1,INFO,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250";
    public const string Ready = "NB1,READY,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250";
    private readonly SensorCounter counter = new();
    private readonly string expectedPong;
    private bool pongReceived, identityReceived;
    private int samples;

    public string PingCommand { get; }
    public bool IsRecognized => pongReceived && identityReceived && samples >= 3;
    public SensorSample? Latest { get; private set; }
    public long Pulses => counter.Pulses;
    public SensorContactTiming? Contact { get; private set; }

    public SensorProtocol(Guid challenge)
    {
        string nonce = challenge.ToString("N");
        PingCommand = "PING " + nonce;
        expectedPong = "NB1,PONG," + nonce;
    }

    /// <summary>A restart or malformed stream ends this connection; it never starts a new session silently.</summary>
    public void Accept(string line)
    {
        if (line == expectedPong) { pongReceived = true; return; }
        if (line == Info)
        {
            identityReceived = true;
            return;
        }
        if (line == Ready)
        {
            if (Latest is not null) throw new InvalidOperationException("The board restarted. Reconnect the bike to start a new reading.");
            return;
        }
        if (line.StartsWith("NB1,CONTACT,", StringComparison.Ordinal))
        {
            if (!identityReceived) { _ = SensorContactTiming.Parse(line); return; }
            Contact = SensorContactTiming.Parse(line);
            return;
        }

        var sample = SensorSample.Parse(line);
        counter.Accept(sample);
        Latest = sample;
        samples++;
    }
}
