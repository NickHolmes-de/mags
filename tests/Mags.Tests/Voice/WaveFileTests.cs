using System.Buffers.Binary;
using System.Text;
using Mags.Voice.Audio;

namespace Mags.Tests.Voice;

public sealed class WaveFileTests
{
    [Fact]
    public void Read_MonoSixteenBitAtTheRate_GivesItsSamples()
    {
        var samples = WaveFile.Read(Wave(16_000, [0, 16384, -16384, short.MaxValue]), 16_000);

        Assert.NotNull(samples);
        Assert.Equal([0f, 0.5f, -0.5f, 1f], samples.Select(s => MathF.Round(s, 3)));
    }

    [Fact]
    public void Read_AnotherRateOrNoWave_GivesNull()
    {
        Assert.Null(WaveFile.Read(Wave(44_100, [1]), 16_000));
        Assert.Null(WaveFile.Read("not a wave"u8, 16_000));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(40)]
    public void Read_ChunkSizeNearIntMaxValue_GivesNull(int sizeOffset)
    {
        var bytes = Wave(16_000, [1, 2]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(sizeOffset), 0x7FFFFFF8);

        Assert.Null(WaveFile.Read(bytes, 16_000));
    }

    /// <summary>The bytes of a mono 16-bit PCM WAV file at <paramref name="rate"/>.</summary>
    private static byte[] Wave(int rate, short[] samples)
    {
        var data = samples.Length * 2;
        var bytes = new byte[44 + data];
        var span = bytes.AsSpan();
        Encoding.ASCII.GetBytes("RIFF", span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + data);
        Encoding.ASCII.GetBytes("WAVEfmt ", span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        Encoding.ASCII.GetBytes("data", span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], data);
        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(span[(44 + (i * 2))..], samples[i]);
        }

        return bytes;
    }
}
