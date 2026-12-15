using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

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
