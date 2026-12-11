using Mags.GameData.Extraction;
using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// Maps the extraction's ships to the <c>universe</c> tables <c>ships</c> and <c>ship_loadouts</c> (docs/universe-store.md
/// "Ships"), which the extraction's command writes into the universe's file (<see cref="UniverseFile"/>). The app reads
/// them only by copying the file's tables, so no mapping back is needed.
/// </summary>
internal static class ShipsAdapter
{
    /// <summary>Adds the rows of <paramref name="ships"/> to <paramref name="rows"/>, the <c>universe</c> schema's.</summary>
    public static void Add(StoreRows rows, IEnumerable<ExtractedShip> ships)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(ships);
        foreach (var ship in ships)
        {
            rows.Add(StoreTables.Ships,
                ship.Class,
                SpokenText.ShipName(ship.Class),
                ship.Name,
                ship.Stock ? StoreTables.Yes : StoreTables.No,
                ship.Kind,
                ship.Manufacturer,
                ship.Career,
                ship.Role,
                ship.CrewCount is { } crew ? (long)crew : null,
                ship.CargoScu,
                ship.OreScu,
                ship.HydrogenScu,
                ship.QuantumFuelScu,
                ship.ShieldPoints,
                ship.ShieldRegenPointsPerSecond,
                ship.PowerSegments,
                ship.CoolantUnits,
                ship.QuantumSpeedKmPerSecond,
                ship.Description);
            foreach (var item in ship.Loadout)
            {
                rows.Add(StoreTables.ShipLoadouts, ship.Class, item);
            }
        }
    }
}
