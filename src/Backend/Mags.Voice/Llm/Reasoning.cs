using System.Text.RegularExpressions;
using Mags.Text;

namespace Mags.Voice.Llm;

/// <summary>
/// The model's reasoning about how to answer ("This is opinion, so no query is needed, but I'll speak from what I know of
/// the verse."), held back before it is spoken, so that the player hears only what Mags says to them
/// (docs/voice-llm.md "The Crew Member", #659, #711). A sentence is reasoning when it names a query, the prompt's word
/// for the tool, which Mags never says to the player, and holds no digit, so that a sentence that carries a figure the
/// player asked for is spoken even when it breaks the rule. The answer's opening is read for "the player" and the rules'
/// words too, which a sentence later in the answer may hold in the world ("how the player and the crew are holding up").
/// </summary>
public static partial class Reasoning
{
    /// <summary>Whether <paramref name="sentence"/>, which an answer opens with, is the model's reasoning rather than what Mags says.</summary>
    public static bool Is(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return (Query().IsMatch(sentence) || OpeningWords().IsMatch(sentence)) && !sentence.Any(char.IsAsciiDigit);
    }

    /// <summary>
    /// Whether <paramref name="sentence"/>, after the answer's opening, is the model's reasoning rather than what Mags
    /// says: one that names a query, holds no digit and asks nothing, so that an offer or a question back is spoken.
    /// </summary>
    public static bool IsLater(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return Query().IsMatch(sentence) && !sentence.Any(char.IsAsciiDigit) && !sentence.TrimEnd('"', '\'', ' ').EndsWith('?');
    }

    /// <summary>
    /// The reasoning in <paramref name="text"/> as the model wrote it, read as the app reads an answer
    /// (<c>SpokenAnswer</c>): each sentence until the first that is spoken, with any speaker's label taken off it, a
    /// sentence that was only a label or was reasoning read as the opening again; then each later sentence that is
    /// reasoning.
    /// </summary>
    public static Opening At(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string? label = null;
        var opening = true;
        var held = new List<string>();
        foreach (var sentence in Sentence.Split(text))
        {
            if (!opening)
            {
                if (IsLater(sentence.Trim()))
                {
                    held.Add(sentence.Trim());
                }

                continue;
            }

            label ??= SpeakerLabel.At(sentence);
            var said = SpeakerLabel.Off(sentence).Trim();
            if (said.Length > 0 && !Is(said))
            {
                opening = false;
                continue;
            }

            if (said.Length > 0)
            {
                held.Add(said);
            }
        }

        return new(label, held);
    }

    // "query" in any of its forms, as a whole word in any case: the prompt's word for the tool, which Mags, speaking to
    // the player in the world, has no use for.
    [GeneratedRegex(@"\bquer(?:y|ies|ying|ied)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Query();

    // The prompt's words for who asks and for its rules, read at the opening alone, where each came (#711), since later
    // a sentence may name the player as its answer, or say a thing is not in character for a faction.
    [GeneratedRegex(@"\b(?:the\s+player|in[\s-]+character|wry[\s-]+clauses?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpeningWords();
}

/// <summary>What an answer holds as the model wrote it that the app does not speak.</summary>
/// <param name="Label">The first label naming its speaker, without its markup; null when none (<see cref="SpeakerLabel"/>).</param>
/// <param name="Held">The sentences of reasoning held back, at its opening and later, each without its label; empty when none.</param>
public sealed record Opening(string? Label, IReadOnlyList<string> Held);
