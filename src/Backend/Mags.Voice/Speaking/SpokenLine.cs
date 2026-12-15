namespace Mags.Voice.Speaking;

/// <summary>What a line the speaker starts is (docs/overlay.md "The Voice Panel").</summary>
public enum SpokenKind
{
    /// <summary>A fixed line that answers the player, or one of the app's own phrases.</summary>
    Fixed,

    /// <summary>A callout's fixed line.</summary>
    Callout,

    /// <summary>A sentence of an answer.</summary>
    Answer,

    /// <summary>A sentence of a debrief.</summary>
    Debrief,
}

/// <summary>
/// A line as the speaker starts it: a fixed line's words, or a sentence of dynamic text as written. It is held in memory
/// only, and never logged (DATA-19).
/// </summary>
public sealed record SpokenLine(SpokenKind Kind, string Text)
{
    /// <summary>Never the text, so that a record printed by mistake can't put it in the log.</summary>
    public override string ToString() => $"SpokenLine {{ Kind = {Kind} }}";
}
