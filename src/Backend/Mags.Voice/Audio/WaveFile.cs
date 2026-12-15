using System.Buffers.Binary;

namespace Mags.Voice.Audio;

/// <summary>
/// Reads a WAV file's samples, for the developer's measures of the speech-to-text, which read recordings of their own
/// (docs/app-measuring.md "Measuring").
/// </summary>
public static class WaveFile
{
    /// <summary>The samples of a WAV file's bytes, or null when they are not mono 16-bit PCM at <paramref name="sampleRate"/>.</summary>
    public static float[]? Read(ReadOnlySpan<byte> bytes, int sampleRate)
    {
        if (bytes.Length < 12 || !bytes[..4].SequenceEqual("RIFF"u8) || !bytes[8..12].SequenceEqual("WAVE"u8))
        {
            return null;
        }

        var formatSeen = false;
        var position = 12;
        while (position + 8 <= bytes.Length)
        {
            var id = bytes.Slice(position, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(bytes[(position + 4)..]);
            var body = position + 8;
            // Compared as the room left, so that a size near int.MaxValue can't overflow body + size.
            if (size < 0 || size > bytes.Length - body)
            {
                return null;
            }

            if (id.SequenceEqual("fmt "u8))
            {
                var format = bytes.Slice(body, size);
                formatSeen = size >= 16 &&
                    BinaryPrimitives.ReadInt16LittleEndian(format) == 1 &&
                    BinaryPrimitives.ReadInt16LittleEndian(format[2..]) == 1 &&
                    BinaryPrimitives.ReadInt32LittleEndian(format[4..]) == sampleRate &&
                    BinaryPrimitives.ReadInt16LittleEndian(format[14..]) == 16;
                if (!formatSeen)
                {
                    return null;
                }
            }
            else if (id.SequenceEqual("data"u8) && formatSeen)
            {
                var samples = new float[size / 2];
                for (var i = 0; i < samples.Length; i++)
                {
                    samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(body + (i * 2))..]) / (float)short.MaxValue;
                }

                return samples;
            }

            position = body + size + (size & 1);
        }

        return null;
    }
}
