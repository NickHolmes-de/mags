namespace Mags.Voice.Phrases;

/// <summary>
/// A prompt <c>voice measure-names</c> hears its clips under (docs/voice-listening.md "Measuring the Names Heard"),
/// built in code so that no name of the player's is written to a file.
/// </summary>
/// <param name="Name">What the output calls it.</param>
/// <param name="Prompt">The prompt, held in memory only.</param>
/// <param name="Tokens">The model's tokens in it.</param>
/// <param name="Offered">The names it offered beyond the app's own, once each.</param>
/// <param name="Kept">How many of them fit.</param>
public sealed record PromptCandidate(string Name, string Prompt, int Tokens, int Offered, int Kept)
{
    /// <summary>The app's own prompt, as it is, uncut (<see cref="PhraseTable.Prompt"/>).</summary>
    public static PromptCandidate Current(Func<string, int> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return new("current", PhraseTable.Prompt, tokens(PhraseTable.Prompt), 0, 0);
    }

    /// <summary>
    /// The app's prompt with <paramref name="names"/> after its own names, cut to fit <paramref name="limit"/> tokens.
    /// <c>whisper.cpp</c> keeps the last tokens of a prompt and cuts its start, where the phrases are, so the cut is
    /// made here instead: the names are added in their order while the prompt fits, and the first that doesn't, with
    /// every name after it, is left out, so that the order is the priority. A name is offered once, with case ignored,
    /// and not when the app's own names hold it.
    /// </summary>
    public static PromptCandidate Cut(string name, IEnumerable<string> names, Func<string, int> tokens, int limit)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(tokens);
        var seen = new HashSet<string>(PhraseTable.GameNames, StringComparer.OrdinalIgnoreCase);
        var offered = names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Where(seen.Add).ToList();

        var kept = new List<string>(PhraseTable.GameNames);
        var prompt = PhraseTable.PromptWith(kept);
        var count = tokens(prompt);
        foreach (var offer in offered)
        {
            kept.Add(offer);
            var longer = PhraseTable.PromptWith(kept);
            var longerCount = tokens(longer);
            if (longerCount > limit)
            {
                kept.RemoveAt(kept.Count - 1);
                break;
            }

            (prompt, count) = (longer, longerCount);
        }

        return new(name, prompt, count, offered.Count, kept.Count - PhraseTable.GameNames.Count);
    }

    /// <summary>
    /// The universe's candidate, the one the app's prompt is (<see cref="PhraseTable.PromptFor"/>): the
    /// <paramref name="places"/> and <paramref name="ships"/>, a place then a ship in turn, so that the cut keeps both.
    /// </summary>
    public static PromptCandidate Universe(IReadOnlyList<string> places, IReadOnlyList<string> ships, Func<string, int> tokens, int limit) =>
        Cut("universe", InTurn(places, ships), tokens, limit);

    /// <summary>The first of each list, then the second of each, and so on, the rest of the longer one last.</summary>
    public static IEnumerable<string> InTurn(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return Alternate(first, second);
    }

    private static IEnumerable<string> Alternate(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        for (var i = 0; i < Math.Max(first.Count, second.Count); i++)
        {
            if (i < first.Count)
            {
                yield return first[i];
            }

            if (i < second.Count)
            {
                yield return second[i];
            }
        }
    }

    /// <summary>Never the prompt, so that a candidate printed by mistake can't name the player's ships or stops (DATA-19).</summary>
    public override string ToString() => $"PromptCandidate {{ Name = {Name}, Tokens = {Tokens}, Kept = {Kept} of {Offered} }}";
}
