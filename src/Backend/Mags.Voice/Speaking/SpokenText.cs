using System.Text.RegularExpressions;
using Mags.Text;

namespace Mags.Voice.Speaking;

/// <summary>
/// The names the app says and the sentences it shows (docs/voice-debriefs.md "Text From the Game Spoken"): a name from
/// the game cleaned of the characters GAME-13 names, a ship's class as a name, and text split into sentences as
/// written.
/// </summary>
public static partial class SpokenText
{
    /// <summary>A maker's code at the start of a ship's class: four capitals and an underscore, as in <c>DRAK_</c>.</summary>
    [GeneratedRegex("^[A-Z]{4}_", RegexOptions.CultureInvariant)]
    private static partial Regex MakerCode();

    /// <summary>
    /// A name from the game, as it may be said or sent: cleaned of GAME-13's characters, and cut at
    /// <see cref="GameText.LongestName"/> characters.
    /// </summary>
    public static string Name(string? fromGame) => GameText.Clean(fromGame, GameText.LongestName);

    /// <summary>
    /// A ship's class said as a name: its underscores made spaces, and a leading maker's code of four capitals
    /// dropped, so that <c>DRAK_Cutlass_Black</c> is "Cutlass Black". A class with no such code is said as it is,
    /// cleaned.
    /// </summary>
    public static string ShipName(string? shipClass)
    {
        var name = Name(shipClass);
        return MakerCode().Replace(name, string.Empty).Replace('_', ' ').Trim();
    }

    /// <summary>The sentences of a text as written, each with its stop, empty ones left out (<see cref="Sentence.Split"/>).</summary>
    public static IReadOnlyList<string> Sentences(string text) => Sentence.Split(text);
}
