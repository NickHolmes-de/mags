using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// The bounds of Mags's notes as they cross the pipe (docs/app-pipe.md "Mags's Notes"): the same as the notes' own rules
/// (<c>NoteRules</c> in <c>Mags.Voice</c>, which this project can't reach), so that a message holds no note the app
/// could not have kept.
/// </summary>
public static class NoteBounds
{
    /// <summary>The most notes kept.</summary>
    public const int MostNotes = 10;

    /// <summary>The longest a note may be, in characters.</summary>
    public const int Longest = 200;

    /// <summary>
    /// Whether <paramref name="index"/> and <paramref name="note"/> are within the bounds: a note's place counted from 0,
    /// below <see cref="MostNotes"/>, and its text, not empty and at most <see cref="Longest"/> characters.
    /// </summary>
    public static bool Holds(int index, string? note) => index is >= 0 and < MostNotes && note is { Length: > 0 and <= Longest };
}

/// <summary>What became of an erase the Notes page asked for, written as its camelCase name.</summary>
[JsonConverter(typeof(NoteErasureConverter))]
public enum NoteErasure
{
    /// <summary>The note, or every note, was erased.</summary>
    Erased,

    /// <summary>Nothing was erased: the note at that place is no longer the one the page showed, or there is none there.</summary>
    Changed,

    /// <summary>Nothing was erased: the notes' file can't be written now.</summary>
    NotWritten,
}

/// <summary>Writes a <see cref="NoteErasure"/> as its camelCase name, and reads no number.</summary>
internal sealed class NoteErasureConverter() : JsonStringEnumConverter<NoteErasure>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
