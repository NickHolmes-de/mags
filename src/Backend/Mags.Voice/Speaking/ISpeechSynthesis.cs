namespace Mags.Voice.Speaking;

/// <summary>
/// The voice that says dynamic text, an answer, a debrief or a remark, a sentence at a time (docs/voice-speaking.md
/// "The Speaking Voice"). The app has no speaking voice for now, so <see cref="SilentVoice"/> stands behind it, and a
/// voice chosen later takes its place, so that the speaker's queue and its pacing stay as they are.
/// </summary>
public interface ISpeechSynthesis
{
    /// <summary>
    /// Says one sentence as written, as plain text with GAME-13's characters taken out (CLOUD-11), returning once it has
    /// been said; false when it said nothing, so that the speaker holds the sentence for its reading time in its place.
    /// </summary>
    /// <exception cref="OperationCanceledException">A press stopped it.</exception>
    bool Say(string sentence, CancellationToken cancellation);
}

/// <summary>The voice that says nothing, so that every sentence is shown for its reading time.</summary>
public sealed class SilentVoice : ISpeechSynthesis
{
    public static SilentVoice Instance { get; } = new();

    private SilentVoice()
    {
    }

    public bool Say(string sentence, CancellationToken cancellation) => false;
}
