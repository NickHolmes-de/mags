using Mags.App;
using Mags.GameData.Extraction;
using Mags.Ledger;
using Mags.Places;
using Mags.Store.Sqlite;
using Mags.Tests.Places;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>The universe's file, written by its own write from a made-up store of places and read back (DEV-7).</summary>
public sealed class UniverseFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("universe-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Written(PlaceStore? store = null)
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, store ?? TestPlaces.Store());
        return path;
    }

    /// <summary>Changes the written file with <paramref name="statements"/>, run in order on a connection of its own.</summary>
    private string Changed(params string[] statements)
    {
        var path = Written();
        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadWrite);
        foreach (var statement in statements)
        {
            connection.Execute(statement);
        }

        return path;
    }

    [Fact]
    public void PathFor_AChannel_IsItsFileInTheUniverseFolder()
    {
        Assert.Equal(Path.Combine(_folder, "universe", "PTU.db"), UniverseFile.PathFor(_folder, "ptu"));
        Assert.Throws<ArgumentException>(() => UniverseFile.PathFor(_folder, @"..\x"));
    }

    [Fact]
    public void Paths_AreLivesFirstThenByChannel_AndNoneWithNoFolder()
    {
        Assert.Empty(UniverseFile.Paths(_folder));
        foreach (var channel in new[] { "PTU", "EPTU", "LIVE" })
        {
            UniverseFile.Write(UniverseFile.PathFor(_folder, channel), TestPlaces.Store());
        }

        Assert.Equal(["LIVE", "EPTU", "PTU"], UniverseFile.Paths(_folder).Select(Path.GetFileNameWithoutExtension));
    }

    [Fact]
    public void Stale_IsAnotherBuildThanTheGames_AndNeverWhileItIsNotKnown()
    {
        var header = UniverseFile.ReadHeader(Written());

        Assert.False(UniverseFile.Stale(header.Build, header.Build));
        Assert.True(UniverseFile.Stale(header.Build, header.Build + "1"));
        Assert.False(UniverseFile.Stale(header.Build, null));
    }

    [Fact]
    public void ReadHeader_IsTheStoresBuild()
    {
        var store = TestPlaces.Store() with { BuiltAt = new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.FromHours(1)).AddTicks(1234567) };

        var header = UniverseFile.ReadHeader(Written(store));

        Assert.Equal(new UniverseHeader(UniverseFile.Format, "LIVE", "sc-alpha-9.9.0", "9.9.1.12345", "1234567", store.BuiltAt), header);
        Assert.Equal(TimeSpan.Zero, header.BuiltAt.Offset);
    }

    [Fact]
    public void Read_APlace_IsThePlaceWritten()
    {
        var written = TestPlaces.Store();

        var read = UniverseFile.Read(Written(written));

        Assert.Equal(written.Places.Select(p => p.Key), read.Places.Select(p => p.Key));
        foreach (var (before, after) in written.Places.Zip(read.Places))
        {
            Assert.Equal(before.Name, after.Name);
            Assert.Equal(before.Kind, after.Kind);
            Assert.Equal(before.Parent, after.Parent);
            Assert.Equal(before.Shown, after.Shown);
            Assert.Equal(before.Position, after.Position);
            Assert.Equal(before.EntityNames, after.EntityNames);

            // Only the services the app knows are written.
            Assert.Equal(before.Services.Where(Services.All.Contains), after.Services);
        }

        Assert.False(read.Places.Single(p => p.Key == "Hidden").Shown);
        Assert.Null(read.Places.Single(p => p.Key == "Unplaced").Position);
        Assert.Equal(["Outpost_Varra_Millers"], read.Places.Single(p => p.Key == "MillersRest").EntityNames);
        Assert.Equal((written.Channel, written.Build), (read.Channel, read.Build));
    }

    [Fact]
    public void Read_ADescription_IsAsTheViewSendsIt()
    {
        var store = TestPlaces.Store();
        var places = store.Places.ToList();
        places[2] = places[2] with { Description = "A world of dust. Its year is 900 days. Storms never end." };
        places[3] = places[3] with { Description = "Built in 2950." };

        var read = UniverseFile.Read(Written(store with { Places = places }));

        Assert.Equal("A world of dust. Storms never end.", read.Places[2].Description);
        Assert.Null(read.Places[3].Description);
    }

    [Fact]
    public void Read_AParentTheStoreLacks_IsNone()
    {
        var store = TestPlaces.Store();
        var places = store.Places.ToList();
        places[4] = places[4] with { Parent = "Gone" };

        Assert.Null(UniverseFile.Read(Written(store with { Places = places })).Places[4].Parent);
    }

    [Fact]
    public void Write_OverAnOldFile_ReplacesIt_AndDeletesWhatAKilledUpdateLeft()
    {
        var path = Written();
        var left = path + ".abc123.tmp";
        File.WriteAllText(left, "half");

        Written(TestPlaces.Store() with { Build = "7654321" });

        Assert.Equal("7654321", UniverseFile.ReadHeader(path).Build);
        Assert.False(File.Exists(left));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    private static readonly ExtractedShip[] Ships =
    [
        new("ANVL_Asgard", "Anvil Asgard", true, "spaceship", "Anvil Aerospace", "Combat", null, 2, 180, null, 15.6, 7.7, 12000, 600, 25, 40, 283.5, ["SHLD_A", "SHLD_A", "QDRV_B"]),
        new("ANVL_Asgard_BIS2950", "Anvil Asgard", false, "spaceship", "Anvil Aerospace", "Combat", null, 2, 180, null, 15.6, 7.7, null, null, null, null, null, []),
    ];

    private static readonly ExtractedItem[] Items =
    [
        new("SHLD_A", "Shimmer", "Shield", 1, "A", "Military", "Gorgon Defender Industries",
            new ExtractedComponent(null, 2, 6000, 300, 8, 4, null, null, null, null, null)),
        new("Helmet_A", "Morningstar Helmet", "Char_Armor_Helmet", null, null, null, null, null),
    ];

    [Fact]
    public void Write_TheItems_FillsItemsAndOnlyTheComponentsStats()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), Ships, Items);

        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadOnly);
        using (var items = connection.Prepare("SELECT item, name, type, size, grade, class, manufacturer FROM items ORDER BY item"))
        {
            Assert.True(items.Step());
            Assert.Equal(("Helmet_A", "Morningstar Helmet"), (items.GetText(0), items.GetText(1)));
            Assert.Equal(SqliteValueKind.Null, items.Kind(3));
            Assert.True(items.Step());
            Assert.Equal(("SHLD_A", "Shield", 1L, "A", "Military", "Gorgon Defender Industries"),
                (items.GetText(0), items.GetText(2), items.GetInt64(3), items.GetText(4), items.GetText(5), items.GetText(6)));
            Assert.False(items.Step());
        }

        using var components = connection.Prepare("SELECT item, power_draw_segments, shield_points, shield_regen_points_per_second, shield_downed_delay_seconds, power_segments FROM components");
        Assert.True(components.Step());
        Assert.Equal(("SHLD_A", 2.0, 6000.0, 300.0, 8.0), (components.GetText(0), components.GetDouble(1), components.GetDouble(2), components.GetDouble(3), components.GetDouble(4)));
        Assert.Equal(SqliteValueKind.Null, components.Kind(5));
        Assert.False(components.Step());
    }

    private static readonly BlueprintsResult Blueprints = new(
        [
            new("BP_Shimmer", "SHLD_A", 8.5, true, [new("Shell", "Torite", null, 0.1, null, 1, 2), new("Coating", null, "Trophy_Eye", null, 4, 0, null)]),
        ],
        [new("Ore_Torite", "Torite (Ore)", "Torite"), new("Torite", "Torite", null)],
        [new("Pool_Escort", "BP_Shimmer")],
        0,
        0);

    [Fact]
    public void Write_TheBlueprints_FillsTheirFourTables()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), blueprints: Blueprints);

        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadOnly);
        using (var blueprints = connection.Prepare("SELECT blueprint, item, craft_minutes, default_blueprint FROM blueprints"))
        {
            Assert.True(blueprints.Step());
            Assert.Equal(("BP_Shimmer", "SHLD_A", 8.5, "yes"), (blueprints.GetText(0), blueprints.GetText(1), blueprints.GetDouble(2), blueprints.GetText(3)));
        }

        using (var parts = connection.Prepare("SELECT slot, resource, item, amount_scu, item_count, least_quality, pick_count FROM recipe_parts ORDER BY slot"))
        {
            Assert.True(parts.Step());
            Assert.Equal(("Coating", "Trophy_Eye", 4L, 0L), (parts.GetText(0), parts.GetText(2), parts.GetInt64(4), parts.GetInt64(5)));
            Assert.Equal((SqliteValueKind.Null, SqliteValueKind.Null, SqliteValueKind.Null), (parts.Kind(1), parts.Kind(3), parts.Kind(6)));
            Assert.True(parts.Step());
            Assert.Equal(("Shell", "Torite", 0.1, 1L, 2L), (parts.GetText(0), parts.GetText(1), parts.GetDouble(3), parts.GetInt64(5), parts.GetInt64(6)));
        }

        using (var resources = connection.Prepare("SELECT resource, name, refined FROM resources WHERE refined IS NOT NULL"))
        {
            Assert.True(resources.Step());
            Assert.Equal(("Ore_Torite", "Torite (Ore)", "Torite"), (resources.GetText(0), resources.GetText(1), resources.GetText(2)));
        }

        Assert.Equal(1, Count(connection, "blueprint_pools"));
    }

    internal static readonly ContractsResult Contracts = new(
        [new("InterSec", "InterSec Defense Solutions")],
        [new("FactionReputationScope", "Reputation")],
        [new("FactionReputationScope", "Rank2", "Contractor", 2200), new("FactionReputationScope", "Rank6", "Elite Contractor", 95250)],
        [
            new("1850226f-16e3-4160-9172-698e5397ed18", "InterSec_Bounty_Nyx_Hard", "Bounty", "Bounty", "InterSec", "FactionReputationScope", "Rank2", "Rank6", -190500, ["MissionLocality.Nyx"], [new("Pool_Escort", 0.25)]),
            new("aabd440e-cbf5-4136-adcf-6b9ca783ac80", "Wikelo_Trade", null, null, null, null, null, null, null, [], []),
        ],
        [new("MissionLocality.Nyx", "StarMapObject.Nyx")],
        0,
        0,
        0);

    [Fact]
    public void ReadContracts_GivesEachContractsIdNameAndFactionsName()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), contracts: Contracts);

        var (channel, contracts) = UniverseFile.ReadContracts(path);

        Assert.Equal(TestPlaces.Store().Channel, channel);
        Assert.Equal(
            [
                new StoreContract("1850226f-16e3-4160-9172-698e5397ed18", "InterSec_Bounty_Nyx_Hard", "InterSec Defense Solutions"),
                new StoreContract("aabd440e-cbf5-4136-adcf-6b9ca783ac80", "Wikelo_Trade", null),
            ],
            contracts.OrderBy(contract => contract.Name, StringComparer.Ordinal));
    }

    [Fact]
    public void ReadShips_GivesEachStockShipsNameAndMaker()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        ExtractedShip[] ships =
        [
            new("ANVL_Asgard", "Anvil Asgard", true, "Spaceship", "Anvil Aerospace", null, null, null, null, null, null, null, null, null, null, null, null, []),
            new("ANVL_Asgard_Collector", "Anvil Asgard", false, "Spaceship", "Anvil Aerospace", null, null, null, null, null, null, null, null, null, null, null, null, []),
            new("XNAA_Nameless", "Nameless", true, null, null, null, null, null, null, null, null, null, null, null, null, null, null, []),
        ];
        UniverseFile.Write(path, TestPlaces.Store(), ships: ships);

        var read = UniverseFile.ReadShips(path);

        Assert.Equal([new UniverseShip("Asgard", "Anvil Aerospace"), new UniverseShip("Nameless", null)], read.OrderBy(ship => ship.Ship, StringComparer.Ordinal));
    }

    [Fact]
    public void Write_TheContracts_FillsTheirSevenTables()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), contracts: Contracts);

        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadOnly);
        using (var contracts = connection.Prepare("SELECT id, name, title, kind, faction, ladder, min_standing, max_standing, gives_reputation, reputation_outcome FROM contracts ORDER BY name"))
        {
            Assert.True(contracts.Step());
            Assert.Equal(("InterSec_Bounty_Nyx_Hard", "InterSec", "Rank2", "Rank6", 190500L, "loss"), (contracts.GetText(1), contracts.GetText(4), contracts.GetText(6), contracts.GetText(7), contracts.GetInt64(8), contracts.GetText(9)));
            Assert.True(contracts.Step());
            Assert.Equal((SqliteValueKind.Null, SqliteValueKind.Null, SqliteValueKind.Null), (contracts.Kind(2), contracts.Kind(8), contracts.Kind(9)));
        }

        using (var standings = connection.Prepare("SELECT ladder, standing, name, min_reputation FROM standings ORDER BY min_reputation DESC"))
        {
            Assert.True(standings.Step());
            Assert.Equal(("Rank6", "Elite Contractor", 95250L), (standings.GetText(1), standings.GetText(2), standings.GetInt64(3)));
        }

        using (var pools = connection.Prepare("SELECT contract, pool, pool_chance_share FROM contract_pools"))
        {
            Assert.True(pools.Step());
            Assert.Equal(("1850226f-16e3-4160-9172-698e5397ed18", "Pool_Escort", 0.25), (pools.GetText(0), pools.GetText(1), pools.GetDouble(2)));
        }

        Assert.Equal((1, 1, 1, 1), (Count(connection, "factions"), Count(connection, "ladders"), Count(connection, "areas"), Count(connection, "contract_areas")));
    }

    private static readonly MiningResult Mining = new(
        [new("HPP_Stanton1a", "StarMapObject.Stanton1a")],
        [new("HPP_Stanton1a", "ship", "Quantainium", 0.125), new("HPP_Stanton1a", "on foot", "Hadanite", 1)],
        [new("Quantainium", "Quantainium (Raw)", [new("Raw_Quantainium", 0.057, 0.783), new("Ore_Beryl", 0.05, 0.1)]), new("Hadanite", null, [])],
        [new("DinyxSolventation", "Dinyx Solventation", "Slow", "Careful")],
        0,
        0,
        0);

    [Fact]
    public void Write_TheMining_FillsItsFiveTables()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), mining: Mining);

        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadOnly);
        using (var rocks = connection.Prepare("SELECT provider, mined_by, rock, rock_share FROM provider_rocks ORDER BY rock_share"))
        {
            Assert.True(rocks.Step());
            Assert.Equal(("HPP_Stanton1a", "ship", "Quantainium", 0.125), (rocks.GetText(0), rocks.GetText(1), rocks.GetText(2), rocks.GetDouble(3)));
        }

        using (var parts = connection.Prepare("SELECT rock, ore, least_share, most_share FROM rock_parts ORDER BY ore DESC"))
        {
            Assert.True(parts.Step());
            Assert.Equal(("Quantainium", "Raw_Quantainium", 0.057, 0.783), (parts.GetText(0), parts.GetText(1), parts.GetDouble(2), parts.GetDouble(3)));
        }

        using (var methods = connection.Prepare("SELECT method, name, speed, yield FROM refining_methods"))
        {
            Assert.True(methods.Step());
            Assert.Equal(("DinyxSolventation", "Dinyx Solventation", "Slow", "Careful"), (methods.GetText(0), methods.GetText(1), methods.GetText(2), methods.GetText(3)));
        }

        Assert.Equal((1, 2, 2), (Count(connection, "provider_places"), Count(connection, "rocks"), Count(connection, "rock_parts")));
    }

    [Fact]
    public void Write_TheShipsSums_AreInTheirColumns()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), Ships);

        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadOnly);
        using var ships = connection.Prepare("SELECT shield_points, shield_regen_points_per_second, power_segments, coolant_units, quantum_speed_km_per_second FROM ships WHERE class = 'ANVL_Asgard'");
        Assert.True(ships.Step());
        Assert.Equal((12000.0, 600.0, 25.0, 40.0, 283.5), (ships.GetDouble(0), ships.GetDouble(1), ships.GetDouble(2), ships.GetDouble(3), ships.GetDouble(4)));
    }

    [Fact]
    public void Write_TheShips_FillsShipsAndTheirLoadouts()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), Ships);

        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadOnly);
        using (var ships = connection.Prepare("SELECT class, ship, name, stock, kind, role, crew_count, cargo_scu, ore_scu, hydrogen_scu FROM ships ORDER BY class"))
        {
            Assert.True(ships.Step());
            Assert.Equal(("ANVL_Asgard", "Asgard", "Anvil Asgard", "yes", "spaceship"), (ships.GetText(0), ships.GetText(1), ships.GetText(2), ships.GetText(3), ships.GetText(4)));
            Assert.Equal(SqliteValueKind.Null, ships.Kind(5));
            Assert.Equal((2L, 180.0, 15.6), (ships.GetInt64(6), ships.GetDouble(7), ships.GetDouble(9)));
            Assert.Equal(SqliteValueKind.Null, ships.Kind(8));
            Assert.True(ships.Step());
            Assert.Equal(("Asgard BIS2950", "no"), (ships.GetText(1), ships.GetText(3)));
            Assert.False(ships.Step());
        }

        using var loadouts = connection.Prepare("SELECT ship, item FROM ship_loadouts");
        var rows = new List<string>();
        while (loadouts.Step())
        {
            rows.Add($"{loadouts.GetText(0)}:{loadouts.GetText(1)}");
        }

        Assert.Equal(["ANVL_Asgard:SHLD_A", "ANVL_Asgard:SHLD_A", "ANVL_Asgard:QDRV_B"], rows);
    }

    [Fact]
    public void Load_TheGamesTables_AreCopiedWithThePlaces()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), Ships, Items, Blueprints, Contracts, Mining);
        using var writer = Universe();

        UniverseFile.Load(writer, UniverseFile.Bytes(path));

        Assert.Equal(2, Count(writer, "ships"));
        Assert.Equal(3, Count(writer, "ship_loadouts"));
        Assert.Equal(2, Count(writer, "items"));
        Assert.Equal(1, Count(writer, "components"));
        Assert.Equal(1, Count(writer, "blueprints"));
        Assert.Equal(2, Count(writer, "recipe_parts"));
        Assert.Equal(2, Count(writer, "resources"));
        Assert.Equal(1, Count(writer, "blueprint_pools"));
        Assert.Equal(2, Count(writer, "contracts"));
        Assert.Equal(2, Count(writer, "standings"));
        Assert.Equal(1, Count(writer, "contract_pools"));
        Assert.Equal(2, Count(writer, "provider_rocks"));
        Assert.Equal(1, Count(writer, "refining_methods"));
        Assert.Equal(TestPlaces.Store().Places.Count, Count(writer, "places"));
    }

    [Theory]
    [InlineData("DROP TABLE ship_loadouts")]
    [InlineData("ALTER TABLE ships DROP COLUMN ore_scu")]
    [InlineData("DROP TABLE components")]
    [InlineData("ALTER TABLE items DROP COLUMN grade")]
    [InlineData("DROP TABLE blueprint_pools")]
    [InlineData("ALTER TABLE recipe_parts DROP COLUMN pick_count")]
    [InlineData("DROP TABLE contract_areas")]
    [InlineData("ALTER TABLE contracts DROP COLUMN gives_reputation")]
    [InlineData("DROP TABLE provider_places")]
    [InlineData("ALTER TABLE rock_parts DROP COLUMN most_share")]
    public void Load_AFileWithoutTheShipsOrAColumnOfThem_IsRefused(string change)
    {
        var path = Changed(change);
        using var writer = Universe();

        Assert.Throws<InvalidDataException>(() => UniverseFile.Load(writer, UniverseFile.Bytes(path)));
        Assert.Equal(0, Count(writer, "places"));
    }

    /// <summary>A connection whose <c>main</c> holds the <c>universe</c> schema's tables, empty, as the crew member's store's writer does.</summary>
    private static SqliteConnection Universe()
    {
        var writer = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create);
        foreach (var table in StoreTables.All.Where(t => t.Schema == StoreTables.Universe))
        {
            writer.Execute(table.Create);
        }

        return writer;
    }

    private static long Count(SqliteConnection connection, string table)
    {
        using var count = connection.Prepare($"SELECT count(*) FROM main.{table}");
        count.Step();
        return count.GetInt64(0);
    }

    public static TheoryData<string[]> Refusals => new()
    {
        { ["UPDATE header SET format = 99"] },
        { ["UPDATE header SET format = 'one'"] },
        { ["DROP TABLE header"] },
        { ["DELETE FROM header"] },
        { ["INSERT INTO header SELECT * FROM header"] },
        { ["INSERT INTO place_positions SELECT * FROM place_positions"] },
        { ["DROP TABLE header", "CREATE VIEW header AS SELECT 1 AS format, 'LIVE' AS channel"] },
        { ["ALTER TABLE place_entities DROP COLUMN entity_name"] },
        { ["DROP TABLE place_positions"] },
        { ["DROP TABLE places", "CREATE VIEW places AS SELECT 1 AS number"] },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Read_AFileItRefuses_ThrowsInvalidData(string[] change) =>
        Assert.Throws<InvalidDataException>(() => UniverseFile.Read(Changed(change)));

    [Fact]
    public void Read_AnotherFormat_SaysBothFormats()
    {
        var refused = Assert.Throws<InvalidDataException>(() => UniverseFile.ReadHeader(Changed("UPDATE header SET format = 99")));

        Assert.Equal($"A universe's file of format 99; the app reads format {UniverseFile.Format}", refused.Message);
    }

    [Fact]
    public void Read_AFileThatIsNotSqlite_NamesSqlitesCodeAlone()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [.. Enumerable.Range(0, 8192).Select(i => (byte)(i * 7))]);

        var refused = Assert.Throws<InvalidDataException>(() => UniverseFile.ReadHeader(path));

        Assert.Matches(@"^A universe's file SQLite can't read \(error \d+\)$", refused.Message);
    }

    [Fact]
    public void ReadHeader_ReadsNoOtherTable()
    {
        // The header alone is read, so a file whose places' tables are gone still gives it.
        var path = Changed("DROP TABLE places");

        Assert.Equal("1234567", UniverseFile.ReadHeader(path).Build);
        Assert.Throws<InvalidDataException>(() => UniverseFile.Read(path));
    }
}
