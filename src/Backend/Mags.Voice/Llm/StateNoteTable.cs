namespace Mags.Voice.Llm;

/// <summary>
/// The state note's fixed table and its order (docs/voice-llm-briefing.md "The State Note"): each item's words, and
/// the place of its kind in the note, so that what the limit drops is what matters least.
/// </summary>
public static class StateNoteTable
{
    /// <summary>The longest note, the sentence's start and end included: about 50 tokens.</summary>
    public const int Longest = 200;

    /// <summary>How the note starts.</summary>
    public const string Start = "Not well now: ";

    /// <summary>How a note ends when items were dropped to fit <see cref="Longest"/>.</summary>
    public const string AndMore = ", and more.";

    /// <summary>Each warning light the note names, by its key as the stream names it; <c>prox</c>, <c>hit</c> and <c>misl</c> are left out.</summary>
    public static IReadOnlyDictionary<string, StateNoteField> Warnings { get; } = new Dictionary<string, StateNoteField>(StringComparer.Ordinal)
    {
        ["pwr"] = StateNoteField.PowerWarning,
        ["wpn"] = StateNoteField.WeaponsWarning,
        ["thr"] = StateNoteField.ThrustersWarning,
        ["shld"] = StateNoteField.ShieldsWarning,
        ["cool"] = StateNoteField.CoolersWarning,
        ["qdrv"] = StateNoteField.QuantumDriveWarning,
        ["radr"] = StateNoteField.RadarWarning,
    };

    /// <summary>Every item the note may hold, with its words.</summary>
    public static IReadOnlyDictionary<StateNoteItem, string> Phrases { get; } = BuildPhrases();

    /// <summary>
    /// The note for <paramref name="items"/>: "Not well now: heart rate high, shields warning (major).", its items in the
    /// note's order and cut to <see cref="Longest"/> with <see cref="AndMore"/>; null with no item, so that all well costs
    /// nothing. It holds no number.
    /// </summary>
    /// <exception cref="ArgumentException">An item is a pairing the note never holds.</exception>
    internal static string? Note(IEnumerable<StateNoteItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var phrases = items
            .Distinct()
            .OrderBy(Rank)
            .ThenBy(item => item.Field)
            .ThenBy(item => item.Band)
            .Select(item => item.Phrase ?? throw new ArgumentException($"The state note holds no {item.Field} {item.Band}", nameof(items)))
            .ToList();
        if (phrases.Count == 0)
        {
            return null;
        }

        var whole = Start + string.Join(", ", phrases) + ".";
        if (whole.Length <= Longest)
        {
            return whole;
        }

        // The first item that does not fit, and every one after it, is dropped, and the note says so.
        var text = Start + phrases[0];
        foreach (var phrase in phrases.Skip(1))
        {
            if (text.Length + 2 + phrase.Length + AndMore.Length > Longest)
            {
                break;
            }

            text += ", " + phrase;
        }

        return text + AndMore;
    }

    /// <summary>
    /// Whether an item is a major one, which sets the register as <c>fuel low</c> does (docs/crew-member-speech.md "The
    /// Tone From the Situation") and keeps Mags's remarks back (docs/voice-callouts.md "When He Never Speaks"): health or
    /// oxygen low, the hull or shields low, or a warning lit at major.
    /// </summary>
    public static bool IsMajor(StateNoteItem item) => item.Band == StateNoteBand.Major || item is
    {
        Field: StateNoteField.Health or StateNoteField.Oxygen or StateNoteField.Hull or StateNoteField.Shields,
        Band: StateNoteBand.Low,
    };

    /// <summary>
    /// The place of an item's kind: the vitals but food and drink, then the hull and shields, then the major warnings,
    /// then food and drink, then the minor warnings, so that what bears on the next minutes comes first.
    /// </summary>
    private static int Rank(StateNoteItem item) => item.Field switch
    {
        StateNoteField.Health or StateNoteField.Oxygen or StateNoteField.BodyTemperature or StateNoteField.HeartRate => 0,
        StateNoteField.Hull or StateNoteField.Shields => 1,
        StateNoteField.Food or StateNoteField.Drink => 3,
        _ => item.Band == StateNoteBand.Major ? 2 : 4,
    };

    private static Dictionary<StateNoteItem, string> BuildPhrases()
    {
        var phrases = new Dictionary<StateNoteItem, string>
        {
            [new(StateNoteField.Health, StateNoteBand.Low)] = "health low",
            [new(StateNoteField.Oxygen, StateNoteBand.Low)] = "oxygen low",
            [new(StateNoteField.BodyTemperature, StateNoteBand.Cold)] = "body temperature cold",
            [new(StateNoteField.BodyTemperature, StateNoteBand.Hot)] = "body temperature hot",
            [new(StateNoteField.HeartRate, StateNoteBand.High)] = "heart rate high",
            [new(StateNoteField.Hull, StateNoteBand.Low)] = "hull low",
            [new(StateNoteField.Shields, StateNoteBand.Low)] = "shields low",
            [new(StateNoteField.Food, StateNoteBand.Low)] = "food low",
            [new(StateNoteField.Drink, StateNoteBand.Low)] = "drink low",
        };
        (StateNoteField Field, string System)[] systems =
        [
            (StateNoteField.PowerWarning, "power"),
            (StateNoteField.WeaponsWarning, "weapons"),
            (StateNoteField.ThrustersWarning, "thrusters"),
            (StateNoteField.ShieldsWarning, "shields"),
            (StateNoteField.CoolersWarning, "coolers"),
            (StateNoteField.QuantumDriveWarning, "quantum drive"),
            (StateNoteField.RadarWarning, "radar"),
        ];
        foreach (var (field, system) in systems)
        {
            phrases[new(field, StateNoteBand.Major)] = $"{system} warning (major)";
            phrases[new(field, StateNoteBand.Minor)] = $"{system} warning (minor)";
        }

        return phrases;
    }
}
