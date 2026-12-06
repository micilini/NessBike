using NessBike.Core.Signals;

namespace NessBike.Tests;

public class AudioSamplesTests
{
    [Fact]
    public void OppositeChannelsArePreservedInsteadOfCancelled()
    {
        byte[] bytes = [0, 64, 0, 192, 0, 32, 0, 224];
        var left = AudioSamples.Analyze(bytes, SampleEncoding.Pcm16, 2, 0);
        var right = AudioSamples.Analyze(bytes, SampleEncoding.Pcm16, 2, 1);
        Assert.Equal(.5, left.Peak);
        Assert.Equal(-.5f, right.Waveform[0]);
        Assert.Equal(left.Rms, right.Rms);
    }

    [Theory]
    [InlineData(SampleEncoding.Pcm16, 2)]
    [InlineData(SampleEncoding.Pcm24, 3)]
    [InlineData(SampleEncoding.Pcm32, 4)]
    public void SignedPcmMinimumDecodesToMinusOne(SampleEncoding encoding, int width)
    {
        byte[] bytes = new byte[width];
        bytes[^1] = 128;
        var result = AudioSamples.Analyze(bytes, encoding, 1, 0);
        Assert.Equal(-1f, result.Waveform[0]);
        Assert.Equal(1, result.ClippedSamples);
    }

    [Fact]
    public void FloatSamplesUseTheirActualEncoding()
    {
        var result = AudioSamples.Analyze(BitConverter.GetBytes(.25f), SampleEncoding.Float32, 1, 0);
        Assert.Equal(.25, result.Rms);
        Assert.Throws<ArgumentException>(() => AudioSamples.Analyze(BitConverter.GetBytes(float.NaN), SampleEncoding.Float32, 1, 0));
    }

    [Fact]
    public void InvalidChannelAndTruncatedFramesAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioSamples.Analyze([], SampleEncoding.Pcm16, 2, 2));
        Assert.Throws<ArgumentException>(() => AudioSamples.Analyze([0], SampleEncoding.Pcm16, 1, 0));
    }
}
