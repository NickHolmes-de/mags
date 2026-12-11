using Mags.Text;

namespace Mags.GameData.Extraction;

/// <summary>
/// The game's own text about a ship or a faction, as the store keeps it (docs/universe-store.md "The Rules for Every
/// Table"): cleaned as a place's description is, without each sentence that holds a digit, so that no figure reaches the
/// LLM from it, then capped as a place's description is. A ship's text loses its opening <c>Manufacturer:</c> and
/// <c>Focus:</c> lines first, since the ship's maker and role are columns of their own, and a word of the ship's own name
/// holds no figure, so that "the 400i" keeps its sentence.
/// </summary>
internal static class VerseText
{
    /// <summary>The lines a ship's text opens with, which name its maker and focus.</summary>
    private static readonly string[] ShipHeadings = ["Manufacturer:", "Focus:"];

    /// <summary>
    /// <paramref name="text"/> as the store keeps it: cleaned (<see cref="PlaceDescriptions.Clean"/>), each sentence
    /// with a digit in a word other than <paramref name="names"/>' left out, and capped (<see cref="PlaceDescriptions.Cap"/>);
    /// null when nothing is left.
    /// </summary>
    /// <param name="names">The words a digit may stand in, compared without case and without the punctuation around them; none by default.</param>
    public static string? Kept(string? text, IReadOnlySet<string>? names = null)
    {
        if (text is null)
        {
            return null;
        }

        // Each line is split into sentences on its own, so that a line with no stop, such as "Crew: 1-2", never joins
        // the next line's sentence and takes it out with its digit.
        var sentences = text.Split(@"\n")
            .Select(PlaceDescriptions.Clean)
            .OfType<string>()
            .SelectMany(Sentence.Split)
            .Where(s => !HoldsFigure(s, names));
        var kept = string.Join(" ", sentences);
        return kept.Length == 0 ? null : PlaceDescriptions.Cap(kept);
    }

    /// <summary>
    /// A ship's text as the store keeps it: its lines, which the game's text separates by <c>\n</c> as two characters,
    /// without those that open with <see cref="ShipHeadings"/>, then <see cref="Kept"/>, the words of
    /// <paramref name="name"/> holding no figure.
    /// </summary>
    public static string? Ship(string? text, string? name = null)
    {
        if (text is null)
        {
            return null;
        }

        var lines = text.Split(@"\n").Where(line => !ShipHeadings.Any(h => line.TrimStart().StartsWith(h, StringComparison.OrdinalIgnoreCase)));
        var names = name is null ? null : Words(name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Kept(string.Join(@"\n", lines), names);
    }

    /// <summary>Whether a word of <paramref name="sentence"/> that is none of <paramref name="names"/> holds a digit.</summary>
    private static bool HoldsFigure(string sentence, IReadOnlySet<string>? names) =>
        Words(sentence).Any(word => word.Any(char.IsAsciiDigit) && names?.Contains(word) != true);

    /// <summary>The words of a text, split at white space, each without the punctuation around it or a possessive's 's.</summary>
    private static IEnumerable<string> Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Bare).Where(w => w.Length > 0);

    private static string Bare(string word)
    {
        var bare = word.Trim(Punctuation);
        foreach (var possessive in Possessives)
        {
            if (bare.EndsWith(possessive, StringComparison.OrdinalIgnoreCase))
            {
                return bare[..^possessive.Length];
            }
        }

        return bare;
    }

    private static readonly string[] Possessives = ["'s", "’s"];

    // The punctuation a word may carry at either end in a sentence: "the 400i," or "(C8R)".
    private static readonly char[] Punctuation = ['.', ',', ';', ':', '!', '?', '(', ')', '"', '\'', '’', '‘', '“', '”'];
}
