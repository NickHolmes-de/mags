using Mags.Text;

namespace Mags.Voice.Llm;

/// <summary>
/// What the crew member's store gives the briefing of the moment (docs/voice-llm-briefing.md "Where and the Ship"),
/// read through its views at an exchange's start: where the player is, as the store of places knows it, with that
/// place's own description; the ship they sit in, with its maker's entry; and whether the charts may be out of date.
/// Every name and entry is the game's developers' own, never text another player can write (GAME-16), and none of it is
/// a figure.
/// </summary>
/// <param name="Place">The place the player is at, only as the store of places names it; null when it knows none.</param>
/// <param name="Description">The place's own description from the charts, cleaned and cut at 300 characters, with no sentence holding a digit; null for none.</param>
/// <param name="Ship">The ship the player sits in, as the ledger names its class; null with none seated.</param>
/// <param name="ChartsDated">Whether the store of places is from another build than the game's.</param>
/// <param name="ShipDescription">The game's text about the ship, as the <c>ships</c> view gives it, with no sentence holding a digit; null for none.</param>
public sealed record BriefingFacts(
    GameName? Place,
    GameName? Body,
    GameName? System,
    string? Description,
    GameName? Ship,
    bool ChartsDated,
    string? ShipDescription = null)
{
    /// <summary>Nothing known: no store, or a read that failed.</summary>
    public static BriefingFacts None { get; } = new(null, null, null, null, null, false);

    /// <summary>
    /// Every name and description the briefing sends, which the number check reads as names, as it reads a result's
    /// (docs/voice-llm-checking.md "Checking the Answer"), so that a digit in a name said from the briefing is not read
    /// as a figure.
    /// </summary>
    public IReadOnlyList<string> Names =>
        [.. new[] { Place?.Text, Body?.Text, System?.Text, Place is null ? null : CleanDescription, Ship?.Text, Ship is null ? null : CleanShipDescription }.OfType<string>()];

    /// <summary>The description as the briefing sends it: cleaned and cut at 300 characters, null for none or empty.</summary>
    internal string? CleanDescription => Cleaned(Description);

    /// <summary>The ship's entry as the briefing sends it: cleaned and cut at 300 characters, null for none or empty.</summary>
    internal string? CleanShipDescription => Cleaned(ShipDescription);

    private static string? Cleaned(string? text) =>
        text is { Length: > 0 } ? GameText.Clean(text, GameText.LongestDescription) : null;
}

/// <summary>
/// The briefing's fixed words and bounds (docs/voice-llm-briefing.md "The Briefing"): each line starts with words of
/// the code's own, and each name from the store is in quotes, so that the model reads it as data, as the names' line's
/// are. It holds no number.
/// </summary>
public static class BriefingTable
{
    /// <summary>How the line of where the player is starts.</summary>
    public const string Where = "At ";

    /// <summary>How the line of the place's description starts.</summary>
    public const string Entry = "Its entry on the charts: ";

    /// <summary>The line that says the charts may be out of date.</summary>
    public const string Dated = "The charts may be out of date.";

    /// <summary>How the line of the ship starts.</summary>
    public const string Aboard = "Aboard ";

    /// <summary>How the line of the ship's entry starts.</summary>
    public const string MakersEntry = "Its maker's entry: ";

    /// <summary>
    /// The longest the store's lines can be: where, with three names of 64 characters, the place's entry of 300, the
    /// dated line, and the ship's name with its entry of 300, each with its words, quotes and stops, about 250 tokens.
    /// The session's lines, the note's 200 and the situation's line come after it.
    /// </summary>
    public const int Longest = 1050;

    /// <summary>
    /// The store's lines of the briefing, in order: where, the place's entry, whether the charts are dated, the ship and
    /// its maker's entry, each only when known; null when none is.
    /// </summary>
    internal static string? Lines(BriefingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var lines = new List<string>();
        if (facts.Place is { } place)
        {
            var where = Quoted(place);
            if (facts.Body is { } body && body != place)
            {
                where += $", on {Quoted(body)}";
            }

            if (facts.System is { } system && system != place)
            {
                where += $", in {Quoted(system)}";
            }

            lines.Add(Where + where + ".");
            if (facts.CleanDescription is { Length: > 0 } description)
            {
                lines.Add(Entry + Quoted(description));
            }
        }

        if (facts.ChartsDated)
        {
            lines.Add(Dated);
        }

        if (facts.Ship is { } ship)
        {
            lines.Add(Aboard + Quoted(ship) + ".");
            if (facts.CleanShipDescription is { Length: > 0 } entry)
            {
                lines.Add(MakersEntry + Quoted(entry));
            }
        }

        return lines.Count == 0 ? null : string.Join(" ", lines);
    }

    /// <summary>A name or description in double quotes, any double quote of its own made single, so that it can't close them.</summary>
    private static string Quoted(string text) => $"\"{text.Replace('"', '\'')}\"";
}
