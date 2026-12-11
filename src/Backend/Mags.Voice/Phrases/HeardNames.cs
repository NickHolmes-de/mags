namespace Mags.Voice.Phrases;

/// <summary>
/// How <c>voice measure-names</c> scores a clip's text (docs/voice-listening.md "Measuring the Names Heard"): a name
/// heard as spelt, and a command still matched as the app matches it.
/// </summary>
public static class HeardNames
{
    private static readonly char[] Gaps = [' ', ','];

    /// <summary>
    /// Whether <paramref name="text"/> holds <paramref name="name"/> as spelt: both normalised as the phrases are
    /// matched (<see cref="PhraseMatcher.Normalise"/>), so that case, punctuation and hyphens don't count, and the name's
    /// words then a run of the text's words, so that "Area 18" is not "Area18" and "Cutlass" is not "Cutlass Black".
    /// </summary>
    public static bool Holds(string text, string name)
    {
        var words = Words(text);
        var wanted = Words(name);
        if (wanted.Length == 0)
        {
            return false;
        }

        for (var start = 0; start + wanted.Length <= words.Length; start++)
        {
            if (words.AsSpan(start, wanted.Length).SequenceEqual(wanted))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The phrase <paramref name="text"/> says, as the app matches it: a fixed phrase when it is the one command, or a
    /// confirmation or one of the app's own phrases; null for anything else, several commands included.
    /// </summary>
    public static string? Phrase(string text) => PhraseMatcher.Match(text) switch
    {
        HeardCommands { Phrases: [var command] } => command.Phrase,
        HeardWholePhrase whole => whole.Phrase.Phrase,
        _ => null,
    };

    private static string[] Words(string text) => PhraseMatcher.Normalise(text).Split(Gaps, StringSplitOptions.RemoveEmptyEntries);
}
