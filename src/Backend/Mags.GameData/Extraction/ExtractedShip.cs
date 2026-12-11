namespace Mags.GameData.Extraction;

/// <summary>
/// A ship record a player may own, as the extraction reads it (docs/universe-store.md "Ships"), each figure summed over
/// its flattened stock loadout and null where it has none.
/// </summary>
/// <param name="Class">The record's name without its struct, <c>ANVL_Asgard</c>, as the game sends it.</param>
/// <param name="Name">Its display name, "Anvil Asgard".</param>
/// <param name="Stock">Whether it is the record its name stands for: of the kept records with its name, the one whose
/// class is shortest, and of those the first in ordinal order.</param>
/// <param name="Kind"><see cref="ShipsExtraction.Spaceship"/>, <see cref="ShipsExtraction.GroundVehicle"/>, or null for another.</param>
/// <param name="Manufacturer">Its maker's name.</param>
/// <param name="Career">Its career's name.</param>
/// <param name="Role">Its role's name.</param>
/// <param name="CrewCount">Its crew.</param>
/// <param name="CargoScu">Its cargo grids' cells of 1.25 m.</param>
/// <param name="OreScu">Its containers that hold inert materials: an ore hold.</param>
/// <param name="HydrogenScu">Its hydrogen tanks.</param>
/// <param name="QuantumFuelScu">Its quantum fuel tanks.</param>
/// <param name="ShieldPoints">Its shields' health.</param>
/// <param name="ShieldRegenPointsPerSecond">Its shields' regeneration a second.</param>
/// <param name="PowerSegments">Its power plants' output.</param>
/// <param name="CoolantUnits">Its coolers' output.</param>
/// <param name="QuantumSpeedKmPerSecond">Its quantum drive's speed.</param>
/// <param name="Loadout">The classes of its loadout's components, ship's guns and missiles, one for each filled port.</param>
/// <param name="Description">The game's text about it, as <see cref="VerseText.Ship"/> keeps it; null for none.</param>
public sealed record ExtractedShip(
    string Class,
    string Name,
    bool Stock,
    string? Kind,
    string? Manufacturer,
    string? Career,
    string? Role,
    int? CrewCount,
    double? CargoScu,
    double? OreScu,
    double? HydrogenScu,
    double? QuantumFuelScu,
    double? ShieldPoints,
    double? ShieldRegenPointsPerSecond,
    double? PowerSegments,
    double? CoolantUnits,
    double? QuantumSpeedKmPerSecond,
    IReadOnlyList<string> Loadout,
    string? Description = null);
