using System.Globalization;
using NessBike.Core.Sensors;

namespace NessBike.Tests;

public sealed class SensorCounterTests
{
    [Fact]
    public void WireNumbersIgnoreCurrentCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var sample = SensorSample.Parse("NB1,SAMPLE,294,73505,10,1,59728752");
            Assert.Equal(new SensorSample(294, 73505, 10, 1, 59728752), sample);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Theory]
    [InlineData("NB1,SAMPLE,1,250,0,1")]
    [InlineData("NB1,SAMPLE,1,250,0,1,0,extra")]
    [InlineData("NB1,SAMPLE,1,250,-1,1,0")]
    [InlineData("NB1,SAMPLE,1,250,4294967296,1,0")]
    [InlineData("NB1,SAMPLE,1,250,1.5,1,0")]
    [InlineData("NB1,SAMPLE,1,250,0,2,0")]
    [InlineData("NB1,SAMPLE, 1,250,0,1,0")]
    [InlineData("NB1,INFO,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250")]
    public void InvalidFramesAreRejected(string line) =>
        Assert.Throws<FormatException>(() => SensorSample.Parse(line));

    [Fact]
    public void ExistingBoardCountIsBaselineAndAllNewIncrementsArePreserved()
    {
        var counter = new SensorCounter();
        counter.Accept(new(10, 2500, 90, 1, 2400000));
        counter.Accept(new(11, 2750, 93, 0, 2720000));
        counter.Accept(new(12, 3000, 93, 1, 2720000));
        Assert.Equal(3, counter.Pulses);
    }

    [Fact]
    public void SequenceClockCountAndMicrosecondsCanWrap()
    {
        var counter = new SensorCounter();
        counter.Accept(new(uint.MaxValue, uint.MaxValue - 124, uint.MaxValue, 1, uint.MaxValue - 20));
        counter.Accept(new(0, 125, 1, 0, 100000));
        Assert.Equal(2, counter.Pulses);
    }

    [Theory]
    [InlineData(10u, 2750u, 100u, 2500000u)] // Duplicate sequence.
    [InlineData(12u, 2750u, 100u, 2500000u)] // Lost sample.
    [InlineData(1u, 250u, 0u, 0u)] // Board reset.
    [InlineData(11u, 2500u, 100u, 2500000u)] // Frozen clock.
    [InlineData(11u, 5001u, 100u, 2500000u)] // Long gap.
    [InlineData(11u, 2750u, 99u, 2500000u)] // Counter went backwards.
    [InlineData(11u, 2750u, 152u, 2700000u)] // More than 51 events in 250 ms.
    [InlineData(11u, 2750u, 100u, 2700000u)] // Timestamp changed without a pulse.
    public void DiscontinuitiesFreezeTheCounter(uint sequence, uint ms, uint pulses, uint lastUs)
    {
        var counter = new SensorCounter();
        counter.Accept(new(10, 2500, 100, 1, 2500000));
        Assert.Throws<InvalidOperationException>(() => counter.Accept(new(sequence, ms, pulses, 1, lastUs)));
        Assert.Equal(0, counter.Pulses);
    }

    [Fact]
    public void GapsCannotBeSilentlyRecoveredByTheNextSample()
    {
        var counter = new SensorCounter();
        counter.Accept(new(1, 250, 0, 1, 0));
        Assert.Throws<InvalidOperationException>(() => counter.Accept(new(3, 750, 1, 0, 700000)));
        Assert.Throws<InvalidOperationException>(() => counter.Accept(new(4, 1000, 2, 0, 950000)));
        Assert.Equal(0, counter.Pulses);
    }
}
