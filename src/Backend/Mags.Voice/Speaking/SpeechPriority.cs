namespace Mags.Voice.Speaking;

/// <summary>What is said, in the order it goes first (docs/voice-callouts.md "The Rules").</summary>
public enum SpeechPriority
{
    /// <summary>What answers the player's own utterance: a clip, the tone, or an answer.</summary>
    Answer,

    /// <summary>A callout, which waits for the end of an answer and plays between two sentences of a debrief.</summary>
    Callout,

    /// <summary>A debrief, which lets a callout or an answer in between its sentences.</summary>
    Debrief,

    /// <summary>
    /// A remark of Mags's at a moment (docs/voice-callouts.md "In the Queue"): last, and letting a callout or an answer in
    /// between its sentences, as a debrief does.
    /// </summary>
    Remark,
}
