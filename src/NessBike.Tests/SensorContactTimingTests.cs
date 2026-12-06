using NessBike.Core.Sensors;

namespace NessBike.Tests;

public sealed class SensorContactTimingTests
{
    [Fact]
    public void DiagnosticDurationsDoNotCreateAdditionalPulses()
    {
        var challenge = Guid.NewGuid();
        var protocol = new SensorProtocol(challenge);
        protocol.Accept(SensorProtocol.Info);
        protocol.Accept("NB1,PONG," + challenge.ToString("N"));
        protocol.Accept("NB1,SAMPLE,10,2500,90,1,2400000");
        protocol.Accept("NB1,CONTACT,90,120,1800000,2");
        protocol.Accept("NB1,SAMPLE,11,2750,91,0,2720000");
        protocol.Accept("NB1,CONTACT,91,4000,250000,3");
        protocol.Accept("NB1,SAMPLE,12,3000,91,1,2720000");
        Assert.True(protocol.IsRecognized);
        Assert.Equal(1, protocol.Pulses);
        Assert.Equal(new SensorContactTiming(91, 4000, 250000, 3), protocol.Contact);
    }

    [Fact]
    public void MalformedTimingsAfterIdentityAreRejected()
    {
        var protocol = new SensorProtocol(Guid.NewGuid());
        protocol.Accept(SensorProtocol.Info);
        Assert.Throws<FormatException>(() => protocol.Accept("NB1,CONTACT,1,invalid,1800000,2"));
    }

    [Fact]
    public void UnsolicitedTimingsBeforeHandshakeCannotRecognizeOrIncrement()
    {
        var protocol = new SensorProtocol(Guid.NewGuid());
        protocol.Accept("NB1,CONTACT,90,120,1800000,2");
        Assert.False(protocol.IsRecognized);
        Assert.Null(protocol.Contact);
        Assert.Equal(0, protocol.Pulses);
    }

    [Theory]
    [InlineData("NB1,CONTACT,1,120,1800000")]
    [InlineData("NB1,CONTACT,1,120,1800000,2,extra")]
    [InlineData("NB1,CONTACT,1,-120,1800000,2")]
    [InlineData("NB1,CONTACT,1,4294967296,1800000,2")]
    [InlineData("NB1,CONTACT,1,1.5,1800000,2")]
    public void InvalidContactTimingsAreRejected(string frame) =>
        Assert.Throws<FormatException>(() => SensorContactTiming.Parse(frame));
}
