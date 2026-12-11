using Mags.GameData.DataForge;
using static Mags.GameData.Extraction.ItemReader;

namespace Mags.GameData.Extraction;

/// <summary>
/// The ships a player may own, from the DataForge database's vehicle records and <c>global.ini</c> (docs/game-data.md
/// "Ships", docs/universe-store.md "Ships"): each with its names, its crew, and its cargo, ore hold, tanks, shields,
/// power and cooling summed over its flattened stock loadout, its quantum drive's speed, and the loadout's components,
/// ship's guns and missiles. An entry naming a record the database lacks, or a loadout in an encrypted file, is left out
/// and counted, never read (GAME-18).
/// </summary>
public static class ShipsExtraction
{
    /// <summary>The kind of a ship whose <c>AttachDef.SubType</c> is <c>Vehicle_Spaceship</c>.</summary>
    public const string Spaceship = "spaceship";

    /// <summary>The kind of a ship whose <c>AttachDef.SubType</c> is <c>Vehicle_GroundVehicle</c>.</summary>
    public const string GroundVehicle = "ground vehicle";

    internal const string EntityStruct = "EntityClassDefinition";
    private const string ManualLoadout = "SItemPortLoadoutManualParams";
    private const string FileLoadout = "SItemPortLoadoutXMLParams";

    // How deep a loadout nests at most, beside the check that no item is followed twice on one path.
    private const int DeepestLoadout = 16;

    /// <summary>
    /// The parts of a class, between its underscores, that mark a copy no player owns, compared without case: AI crews,
    /// templates, unmanned, derelict, test and showroom copies, the copies missions use, and records that are no ship.
    /// </summary>
    internal static IReadOnlySet<string> DroppedParts { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "PU", "AI",
        "Template",
        "Unmanned",
        "Derelict", "Wreck", "NoDebris", "Lootable",
        "Display",
        "Test", "Temp", "BMBRCK", "Tutorial", "Teach",
        "Boarded", "Hijacked", "Mission", "Drug", "Prison", "NoCrimesAgainst", "Tier", "Indestructible", "NoInterior",
        "SalvageableDebris", "EAObjectiveDestructable", "Probe", "Sentry",
    };

    /// <summary>The item types <c>ship_loadouts</c> keeps: the components' types, ship's guns and missiles.</summary>
    internal static IReadOnlySet<string> LoadoutTypes { get; } = new HashSet<string>(ItemsExtraction.ComponentTypes, StringComparer.Ordinal)
    {
        "WeaponGun", "Missile",
    };

    /// <summary>Whether a record of <paramref name="shipClass"/> is a copy no player owns, by <see cref="DroppedParts"/>.</summary>
    internal static bool IsCopy(string shipClass) => shipClass.Split('_').Any(DroppedParts.Contains);

    /// <summary>The kept ships of <paramref name="records"/>, named from <paramref name="names"/>.</summary>
    internal static ShipsResult Build(DataForgeDatabase records, GlobalIni names) => Build(records, names, new ItemReader(), new HashSet<Guid>());

    /// <summary>
    /// The kept ships of <paramref name="records"/>, named from <paramref name="names"/>, their items read through
    /// <paramref name="items"/>, and every item of their flattened stock loadouts added to <paramref name="stockItems"/>.
    /// </summary>
    internal static ShipsResult Build(DataForgeDatabase records, GlobalIni names, ItemReader items, ISet<Guid> stockItems)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(stockItems);
        var entities = records.RecordsOf(EntityStruct);
        var byClass = new Dictionary<string, DataForgeRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in entities)
        {
            byClass.TryAdd(ClassOf(entity), entity);
        }

        var loadouts = new Loadouts(records, byClass);
        var ships = new List<ExtractedShip>();
        var unreadable = 0;
        foreach (var record in entities)
        {
            // A record a patch changed so that a field is gone or of another type is left out and counted, so that the
            // places and the other ships are still written.
            try
            {
                if (Component(record, "VehicleComponentParams") is not { } vehicle
                    || IsCopy(ClassOf(record))
                    || names.ResolveName(vehicle.GetString("vehicleName")) is not { } name)
                {
                    continue;
                }

                var loadout = loadouts.Flatten(record);
                ships.Add(Ship(record, vehicle, name, names, loadout, items));
                stockItems.UnionWith(loadout.Select(item => item.Id));
            }
            catch (InvalidDataException)
            {
                unreadable++;
            }
        }

        // The stock record of each name: the shortest class, then the first in ordinal order.
        var stock = ships
            .GroupBy(ship => ship.Name, StringComparer.Ordinal)
            .Select(group => group.OrderBy(ship => ship.Class.Length).ThenBy(ship => ship.Class, StringComparer.Ordinal).First().Class)
            .ToHashSet(StringComparer.Ordinal);
        var disagreeing = ships
            .GroupBy(ship => ship.Name, StringComparer.Ordinal)
            .Count(group => group.Select(Figures).Distinct().Skip(1).Any());
        return new ShipsResult(
            [.. ships.Select(ship => ship with { Stock = stock.Contains(ship.Class) })],
            disagreeing,
            loadouts.Missing,
            loadouts.Encrypted,
            unreadable);
    }

    private static ExtractedShip Ship(DataForgeRecord record, DataForgeInstance vehicle, string name, GlobalIni names, List<DataForgeRecord> loadout, ItemReader items)
    {
        double? cargo = null, ore = null, hydrogen = null, quantum = null, shield = null, regen = null, power = null, coolant = null, speed = null;
        var kept = new List<string>();
        foreach (var item in loadout)
        {
            ItemFacts facts;
            try
            {
                facts = items.Facts(item);
            }
            catch (InvalidDataException)
            {
                // Left out of the ship's sums and loadout, so that one item a patch changed keeps no ship out; the
                // items' extraction counts it, since a stock loadout holds it.
                continue;
            }

            var stats = facts.Stats;
            switch (facts.Type)
            {
                case "CargoGrid":
                    cargo = Add(cargo, facts.Cells);
                    break;
                case "Container" when facts.HoldsOre:
                    ore = Add(ore, facts.Capacity);
                    break;
                case "FuelTank":
                    hydrogen = Add(hydrogen, facts.Capacity);
                    break;
                case "QuantumFuelTank":
                    quantum = Add(quantum, facts.Capacity);
                    break;
                case "Shield":
                    shield = Add(shield, stats.ShieldPoints);
                    regen = Add(regen, stats.ShieldRegenPointsPerSecond);
                    break;
                case "PowerPlant":
                    power = Add(power, stats.PowerSegments);
                    break;
                case "Cooler":
                    coolant = Add(coolant, stats.CoolantUnits);
                    break;
                case "QuantumDrive":
                    // The first drive is the ship's: a second one, if a loadout ever held it, is no faster.
                    speed ??= stats.QuantumSpeedKmPerSecond;
                    break;
            }

            if (facts.Type is { } type && LoadoutTypes.Contains(type))
            {
                kept.Add(ClassOf(item));
            }
        }

        var subType = Component(record, "SAttachableComponentParams")?.GetClass("AttachDef").GetString("SubType");
        return new ExtractedShip(
            ClassOf(record),
            name,
            Stock: false,
            subType switch
            {
                "Vehicle_Spaceship" => Spaceship,
                "Vehicle_GroundVehicle" => GroundVehicle,
                _ => null,
            },
            ItemsExtraction.MakerName(vehicle.GetReference("manufacturer"), names),
            names.ResolveName(vehicle.GetString("vehicleCareer")),
            names.ResolveName(vehicle.GetString("vehicleRole")),
            vehicle.GetInt32("crewSize"),
            Rounded(cargo),
            Rounded(ore),
            Rounded(hydrogen),
            Rounded(quantum),
            Rounded(shield),
            Rounded(regen),
            Rounded(power),
            Rounded(coolant),
            Rounded(speed),
            kept,
            vehicle.HasField("vehicleDescription") ? VerseText.Ship(names.ResolveName(vehicle.GetString("vehicleDescription")), name) : null);
    }

    private static double? Add(double? sum, double? value) => value is { } add ? (sum ?? 0) + add : sum;

    // Rounded past any figure the store says, so that a single-precision sum's noise is gone and two records compare.
    private static double? Rounded(double? value) => value is { } v ? Math.Round(v, 6, MidpointRounding.AwayFromZero) : null;

    private static (int?, double?, double?, double?, double?, (double?, double?, double?, double?, double?)) Figures(ExtractedShip ship) =>
        (ship.CrewCount, ship.CargoScu, ship.OreScu, ship.HydrogenScu, ship.QuantumFuelScu,
            (ship.ShieldPoints, ship.ShieldRegenPointsPerSecond, ship.PowerSegments, ship.CoolantUnits, ship.QuantumSpeedKmPerSecond));

    /// <summary>The stock loadouts, flattened, and what was left out counted.</summary>
    private sealed class Loadouts(DataForgeDatabase records, Dictionary<string, DataForgeRecord> byClass)
    {
        /// <summary>The entries that named a record the database lacks.</summary>
        public int Missing { get; private set; }

        /// <summary>The loadouts in an encrypted file.</summary>
        public int Encrypted { get; private set; }

        /// <summary>
        /// The items of <paramref name="ship"/>'s stock loadout, one for each filled port, nested loadouts included: an
        /// entry's own nested loadout where it has one, else its item's own default loadout.
        /// </summary>
        public List<DataForgeRecord> Flatten(DataForgeRecord ship)
        {
            var items = new List<DataForgeRecord>();
            Walk(DefaultLoadout(ship), items, [ship.Id]);
            return items;
        }

        private static DataForgeInstance? DefaultLoadout(DataForgeRecord record) =>
            Component(record, "SEntityComponentDefaultLoadoutParams")?.GetPointer("loadout");

        /// <param name="path">The records whose loadouts lead here, so that a loadout that names an item on its own path is not followed again.</param>
        private void Walk(DataForgeInstance? loadout, List<DataForgeRecord> items, HashSet<Guid> path)
        {
            if (loadout is null || path.Count > DeepestLoadout)
            {
                return;
            }

            if (loadout.StructName != ManualLoadout)
            {
                if (loadout.StructName == FileLoadout)
                {
                    Encrypted++;
                }

                return;
            }

            foreach (var entry in loadout.GetClasses("entries"))
            {
                if (Item(entry) is not { } item)
                {
                    continue;
                }

                items.Add(item);
                if (path.Add(item.Id))
                {
                    Walk(entry.GetPointer("loadout") ?? DefaultLoadout(item), items, path);
                    path.Remove(item.Id);
                }
            }
        }

        /// <summary>
        /// The record an entry names by reference, or else by class, or null for an empty port or a record the database
        /// lacks either way, which is counted.
        /// </summary>
        private DataForgeRecord? Item(DataForgeInstance entry)
        {
            var id = entry.GetReferenceId("entityClassReference");
            var name = entry.GetString("entityClassName");
            if (id == Guid.Empty && name.Length == 0)
            {
                return null;
            }

            return Found((id == Guid.Empty ? null : records.Find(id)) ?? (name.Length == 0 ? null : byClass.GetValueOrDefault(name)));
        }

        private DataForgeRecord? Found(DataForgeRecord? record)
        {
            if (record is null)
            {
                Missing++;
            }

            return record;
        }
    }
}
