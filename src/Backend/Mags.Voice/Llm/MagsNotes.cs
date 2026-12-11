using System.Globalization;
using Mags.Text;

namespace Mags.Voice.Llm;

/// <summary>
/// Mags's notes on the player (docs/crew-member-store.md "Mags's Notes"): read for the briefing of every exchange, and
/// written by <c>keep_note</c>. The app's are its file in the app's folder; <c>measure-llm</c>'s are made up.
/// </summary>
public interface IMagsNotes
{
    /// <summary>
    /// The notes kept, oldest first, each as it was written; none when there are none or they can't be read, which the
    /// implementation logs by the failure's type alone.
    /// </summary>
    IReadOnlyList<string> Read();

    /// <summary>
    /// Keeps <paramref name="note"/>, already checked by <see cref="NoteRules.Check"/>, as a new note, or in place of the
    /// note at <paramref name="replaces"/>, counted from 0, oldest first.
    /// </summary>
    NoteOutcome Keep(string note, int? replaces);
}

/// <summary>What became of a note <c>keep_note</c> asked to keep.</summary>
public enum NoteOutcome
{
    /// <summary>Kept as a new note.</summary>
    Kept,

    /// <summary>Kept in place of the note it named.</summary>
    Replaced,

    /// <summary>Not kept: the notes are full, and it named none to replace.</summary>
    Full,

    /// <summary>Not kept: it named a note to replace that there is not.</summary>
    NoSuchNote,

    /// <summary>Not kept: the notes can't be read or written now.</summary>
    NotWritten,
}

/// <summary>
/// The rules every note keeps, checked as <c>keep_note</c> is parsed and again as the notes are read for the briefing,
/// so that a note edited by hand is sent only as one Mags could have kept (docs/crew-member-store.md "Mags's Notes"):
/// at most <see cref="Longest"/> characters once cleaned of GAME-13's characters, no digit, and at most
/// <see cref="MostNotes"/> notes, a page.
/// </summary>
public static class NoteRules
{
    /// <summary>The most notes kept: ten lines of <see cref="Longest"/>, a page.</summary>
    public const int MostNotes = 10;

    /// <summary>The longest a note may be, in characters, once cleaned.</summary>
    public const int Longest = 200;

    /// <summary>The letter each note is named by in the briefing and in <c>keep_note</c>'s <c>replaces</c>, in order.</summary>
    public static IReadOnlyList<string> Letters { get; } = ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j"];

    /// <summary>
    /// The note as it is kept, cleaned of GAME-13's characters and trimmed, and null; or null and the reason it is
    /// refused, from the code's fixed set: empty, longer than <see cref="Longest"/>, or holding a number character of
    /// any kind (a digit, a fraction, a superscript or a numeral), since the briefing holds no figure.
    /// </summary>
    public static (string? Note, string? Refused) Check(string? note)
    {
        var clean = GameText.Clean(note, Longest + 1);
        return clean switch
        {
            { Length: 0 } => (null, "the note is empty"),
            { Length: > Longest } => (null, string.Create(CultureInfo.InvariantCulture, $"the note is longer than {Longest} characters")),
            _ when clean.Any(char.IsNumber) => (null, "a note holds no number: say it in words, or leave it out"),
            _ => (clean, null),
        };
    }

    /// <summary>The notes as the briefing sends them: the first <see cref="MostNotes"/> that pass <see cref="Check"/>, each cleaned.</summary>
    public static IReadOnlyList<string> Sendable(IEnumerable<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        return [.. notes.Select(n => Check(n).Note).OfType<string>().Take(MostNotes)];
    }
}

/// <summary>
/// The briefing's line of Mags's notes (docs/voice-llm-briefing.md "Mags's Notes"): its fixed words, each note in quotes
/// after its letter, any double quote of its own made single, so that it can't close them.
/// </summary>
public static class NotesTable
{
    /// <summary>How the line starts.</summary>
    public const string Start = "Your notes on the player: ";

    /// <summary>
    /// The longest the line can be: its start, and ten notes of 200 characters, each with its letter, quotes and
    /// separator, about 530 tokens.
    /// </summary>
    public const int Longest = 2_120;

    /// <summary>The line, each note after its letter, as <c>(a) "…"; (b) "…".</c>; null with none.</summary>
    public static string? Line(IReadOnlyList<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var sent = NoteRules.Sendable(notes);
        return sent.Count == 0
            ? null
            : Start + string.Join("; ", sent.Select((n, i) => $"({NoteRules.Letters[i]}) \"{n.Replace('"', '\'')}\"")) + ".";
    }
}
