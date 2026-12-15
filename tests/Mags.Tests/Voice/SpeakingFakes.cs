using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

/// <summary>
/// Stands in for the playback device: keeps every sample written. While <see cref="Playing"/> is reset, a stream's
/// drain waits, as if it were still playing, until it is set or the stream is stopped.
/// </summary>
internal sealed class FakeAudioOutput : IAudioOutput
{
    private readonly Lock _gate = new();

    public ManualResetEventSlim Playing { get; } = new(true);

    public List<float> Samples { get; } = [];

    public int Opens { get; private set; }

    /// <summary>Set once a stream waits in its drain.</summary>
    public ManualResetEventSlim Draining { get; } = new(false);

    public bool Fail { get; set; }

    /// <summary>The device last given to <see cref="Use"/>.</summary>
    public string? Device { get; private set; }

    public void Use(string? device) => Device = device;

    public IAudioStream Open(int sampleRate)
    {
        if (Fail)
        {
            throw new AudioOutputException(unchecked((int)0x88890004));
        }

        lock (_gate)
        {
            Opens++;
        }

        return new Stream(this);
    }

    private sealed class Stream(FakeAudioOutput output) : IAudioStream
    {
        public void Write(ReadOnlySpan<float> samples, CancellationToken cancellation)
        {
            lock (output._gate)
            {
                output.Samples.AddRange(samples);
            }
        }

        public void Drain(CancellationToken cancellation)
        {
            output.Draining.Set();
            WaitHandle.WaitAny([output.Playing.WaitHandle, cancellation.WaitHandle]);
            cancellation.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
        }
    }
}

/// <summary>
/// Stands in for a voice behind the seam: each sentence is kept with what happened, in order, and is said, or not when
/// <see cref="Says"/> is false, as <see cref="SilentVoice"/> does.
/// </summary>
internal sealed class FakeVoice(List<string> events) : ISpeechSynthesis
{
    public bool Says { get; set; } = true;

    /// <summary>Run as each sentence is said, so that a test can act part-way.</summary>
    public Action<string>? Saying { get; set; }

    public bool Say(string sentence, CancellationToken cancellation)
    {
        lock (events)
        {
            events.Add($"say {sentence}");
        }

        Saying?.Invoke(sentence);
        cancellation.ThrowIfCancellationRequested();
        return Says;
    }
}
