namespace Mags.Voice.Llm;

/// <summary>
/// An answer's sentences read in order as the app speaks them (docs/voice-llm.md "The Crew Member"): at the opening, a
/// speaker's label is taken off and each sentence of reasoning held back, the sentence after either read as the opening
/// again; once the opening has held <see cref="Preamble"/> sentences, a sentence that speaks no word to the player is
/// held back too, since the model then wrote a preamble rather than an answer (#726); later, only a sentence that
/// <see cref="Reasoning.IsLater"/> holds is.
/// </summary>
/// <param name="preamble">
/// Whether the rule for a long opening holds: true for an answer, false for a moment's remark, which may rightly say a
/// thing with no word to the player ("Home again.") and was not measured under it.
/// </param>
internal sealed class ReasoningReader(bool preamble = true)
{
    /// <summary>The sentences held at the opening after which one must speak to the player to be spoken (#711, #726).</summary>
    public const int Preamble = 3;

    private bool _opening = true;
    private int _openingHeld;

    /// <summary>The first label naming the speaker, without its markup; null when none (<see cref="SpeakerLabel"/>).</summary>
    public string? Label { get; private set; }

    /// <summary>Reads the next sentence of the answer.</summary>
    public SentenceRead Read(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        if (!_opening)
        {
            var later = sentence.Trim();
            return new(later, Reasoning.IsLater(later));
        }

        Label ??= SpeakerLabel.At(sentence);
        var said = SpeakerLabel.Off(sentence).Trim();
        // A sentence that was only a label, or one with nothing to say once it is off ("Mags: ..."), leaves the opening
        // to the next.
        if (!said.Any(char.IsLetterOrDigit))
        {
            return new(string.Empty, Held: false);
        }

        if (Reasoning.Is(said) || (preamble && _openingHeld >= Preamble && Reasoning.IsPreamble(said)))
        {
            _openingHeld++;
            return new(said, Held: true);
        }

        _opening = false;
        return new(said, Held: false);
    }
}

/// <summary>A sentence of an answer as read.</summary>
/// <param name="Text">The sentence, trimmed and without any speaker's label; empty when nothing to say was left at the opening.</param>
/// <param name="Held">Whether it is held back as reasoning.</param>
internal readonly record struct SentenceRead(string Text, bool Held)
{
    /// <summary>Whether it is spoken.</summary>
    public bool Spoken => !Held && Text.Length > 0;
}
