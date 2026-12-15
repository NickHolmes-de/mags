namespace Mags.Voice.Speaking;

/// <summary>
/// A fixed line of <see cref="FixedLines"/>. <paramref name="StillDue"/>, for a callout, is asked just before it is
/// shown, and the line is dropped when its condition no longer holds.
/// </summary>
/// <param name="Ended">
/// Called once the line is done with: true when it began to be shown, and its reading time then ran out or a press cut
/// it off; false when it was dropped, or the speaker was off. It is called on the speaker's thread, or on the caller's
/// for a line dropped from the queue or never queued, so that a destructive command's question can time its
/// confirmation from the end of its reading time (docs/voice-commands.md "Destructive Actions").
/// </param>
public sealed record LineSaying(string Name, SpeechPriority Priority = SpeechPriority.Answer, Func<bool>? StillDue = null, Action<bool>? Ended = null);


/// <summary>Dynamic text, shown and handed to the voice: an answer, a debrief or a remark. It is held only until it is shown.</summary>
/// <param name="Exchange">
/// For an answer or a remark, the token of its exchange, so that a sentence still queued once the player has moved on
/// is dropped (docs/voice-llm.md "One Exchange"); none for a debrief.
/// </param>
/// <param name="Begun">
/// Called once, on the speaker's thread, as its first sentence starts to be heard or shown, and never when it is dropped
/// before then, so that a remark is held for a follow-up only once the player has heard it (docs/voice-callouts.md "The
/// Exchange").
/// </param>
/// <param name="StillDue">
/// For a remark, asked just before it is shown, so that it is dropped when trouble, a mute or the switch has silenced it
/// meanwhile (docs/voice-callouts.md "When He Never Speaks"); none shows it.
/// </param>
public sealed record TextSaying(string Text, SpeechPriority Priority = SpeechPriority.Answer, Action? Begun = null, Func<bool>? StillDue = null, CancellationToken Exchange = default)
{
    /// <summary>The text is never shown, so that no log or exception's message can carry it (DATA-19).</summary>
    public override string ToString() => $"TextSaying {{ Priority = {Priority} }}";
}

/// <summary>
/// Something the app says: a case of its own for a fixed line and dynamic text, so that a new case is a compile error
/// until the speaker shows it.
/// </summary>
public union Saying(LineSaying, TextSaying)
{
    /// <summary>Its place in the queue.</summary>
    public SpeechPriority Priority => this switch
    {
        LineSaying line => line.Priority,
        TextSaying text => text.Priority,
    };
}
