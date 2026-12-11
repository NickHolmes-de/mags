namespace Mags.GameData.Extraction;

/// <summary>
/// A faction, its record's name without its struct, its name, and the game's text about it as
/// <see cref="VerseText.Kept"/> keeps it; each null where it has none.
/// </summary>
public sealed record ExtractedFaction(string Faction, string? Name, string? Description = null);
