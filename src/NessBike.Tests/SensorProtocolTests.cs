using NessBike.Core.Sensors;

namespace NessBike.Tests;

public sealed class SensorProtocolTests
{
    private static readonly Guid Challenge = Guid.Parse("10841905-b007-4bc0-ab94-438d9098b094");

    [Fact]
    public void IdentityAloneCannotRecognizeADevice()
    {
        var protocol = new SensorProtocol(Challenge);
        protocol.Accept(SensorProtocol.Info);
        FeedSamples(protocol);
        Assert.False(protocol.IsRecognized);
        protocol.Accept("NB1,PONG," + Challenge.ToString("N"));
        Assert.True(protocol.IsRecognized);
        Assert.Equal(1, protocol.Pulses);
    }

    [Fact]
    public void AChallengeReplyStillRequiresTheExactFirmwareAndSamples()
    {
        var protocol = new SensorProtocol(Challenge);
        Assert.Equal("PING " + Challenge.ToString("N"), protocol.PingCommand);
        protocol.Accept("NB1,PONG," + Challenge.ToString("N"));
        protocol.Accept(SensorProtocol.Info);
        Assert.False(protocol.IsRecognized);
        FeedSamples(protocol);
        Assert.True(protocol.IsRecognized);
    }

    [Fact]
    public void AnOldChallengeOrAnotherFirmwareCannotBeAccepted()
    {
        var protocol = new SensorProtocol(Challenge);
        Assert.Throws<FormatException>(() => protocol.Accept("NB1,PONG,old-message"));
        Assert.Throws<FormatException>(() => protocol.Accept("NB1,INFO,BENCH_CHECK,1"));
    }

    [Fact]
    public void ABoardRestartDoesNotResetTheDisplayedTotalSilently()
    {
        var protocol = new SensorProtocol(Challenge);
        protocol.Accept(SensorProtocol.Ready);
        FeedSamples(protocol);
        Assert.Throws<InvalidOperationException>(() => protocol.Accept(SensorProtocol.Ready));
        Assert.Equal(1, protocol.Pulses);
    }

    private static void FeedSamples(SensorProtocol protocol)
    {
        protocol.Accept("NB1,SAMPLE,10,2500,90,1,2400000");
        protocol.Accept("NB1,SAMPLE,11,2750,91,0,2720000");
        protocol.Accept("NB1,SAMPLE,12,3000,91,1,2720000");
    }

    [Fact]
    public void OurSignatureIsRecognizedWithContactTimings()
    {
        var protocol = new SensorProtocol(Challenge);
        protocol.Accept(SensorProtocol.Ready);
        protocol.Accept(SensorProtocol.Info);
        protocol.Accept("NB1,PONG," + Challenge.ToString("N"));
        FeedSamples(protocol);
        protocol.Accept("NB1,CONTACT,91,10000,250000,1");
        Assert.True(protocol.IsRecognized);
        Assert.Equal(1, protocol.Pulses);
    }

    [Fact]
    public void AnotherPinConfigurationDoesNotPassDiscovery()
    {
        var protocol = new SensorProtocol(Challenge);
        Assert.Throws<FormatException>(() => protocol.Accept("NB1,INFO,SENSOR_PROBE,D3,INPUT_PULLUP,5000,250"));
        Assert.False(protocol.IsRecognized);
    }
}
