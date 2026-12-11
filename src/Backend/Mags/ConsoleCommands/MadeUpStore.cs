using Mags.App;
using Mags.Calendar;
using Mags.Game.Bindings;
using Mags.GameData.Extraction;
using Mags.GameState;
using Mags.Ledger;
using Mags.Logging;
using Mags.Places;
using Mags.Store.Queries;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;

namespace Mags.ConsoleCommands;

/// <summary>
/// A made-up crew member's store for <c>measure-llm</c>: the app's own tables (<see cref="CrewStore"/>), filled with
/// invented runs, legs, stops and running costs, the player at Everus Harbor in the Cutlass, the made-up world's
/// places written by the app's own <see cref="PlacesAdapter"/>, so that <c>place_named</c> and the views know the same
/// places, and a few ships, their stock loadouts and components, blueprints, contracts with their factions and
/// standings, resources and where they are mined, with invented figures, written by the extraction's own adapters; read through the app's own views (<see cref="QueryViews"/>) and places' functions
/// (<see cref="PlaceFunctions"/>) on the guarded connection. No player's data
/// reaches the API while <c>query</c> is measured. Its dates are set from the clock: this month's
/// work on its first day and today, last month's on its 15th.
/// </summary>
internal sealed class MadeUpStore : IDisposable
{
    private readonly CrewStore _store;

    public MadeUpStore(TimeProvider? time = null, Action<StoreQueryRun>? ran = null)
    {
        var clock = time ?? TimeProvider.System;
        var now = clock.GetUtcNow();
        var today = LocalCalendar.LocalDate(now, clock.LocalTimeZone);
        _store = CrewStore.Open();
        try
        {
            var history = History(today);
            _store.Write(history);
            _store.Write(Now(history, now));
            var places = new PlaceIndex(MadeUpWorld.MadeUpPlaces());
            var universe = PlacesAdapter.Rows(places);
            ShipsAdapter.Add(universe, Ships);
            ItemsAdapter.Add(universe, Items);
            BlueprintsAdapter.Add(universe, Blueprints);
            ContractsAdapter.Add(universe, Contracts);
            MiningAdapter.Add(universe, Mining);
            _store.Write(universe);
            Connection = QueryViews.Open(_store.Databases, new PlaceFunctions(() => places).All);
        }
        catch
        {
            Dispose();
            throw;
        }

        Tool = new StoreQueryTool(Connection, ran);
    }

    /// <summary>The guarded connection the queries run on.</summary>
    public QueryConnection Connection { get; } = null!;

    /// <summary>The <c>query</c> tool over it.</summary>
    public StoreQueryTool Tool { get; }

    public void Dispose()
    {
        Connection?.Dispose();
        _store.Dispose();
    }

    private const string Cutlass = "Cutlass Black";
    private const string CutlassClass = "DRAK_Cutlass_Black";
    private const string Prospector = "Prospector";
    private const string ProspectorClass = "MISC_Prospector";
    private const string Security = "Crusader Security";
    private const string Covalex = "Covalex Shipping";
    private const string InterSec = "InterSec Defense Solutions";
    private const string Guild = "Bounty Hunters Guild";
    private const string SuperHornet = "Super Hornet";
    private const string SuperHornetClass = "ANVL_Hornet_F7CM_Super";
    private const string Everus = "Everus Harbor";
    private const string Lorville = "Lorville";
    private const string Millers = "Miller's Rest";
    private const string GreenGlade = "Green Glade Station";
    private const string Version = "4.10.0";

    /// <summary>The minutes since the made-up crime stat last rose.</summary>
    internal const int CrimeStatRaisedMinutes = 25;

    /// <summary>The minutes since the made-up player was seen downed.</summary>
    internal const int WoundMinutes = 12;

    /// <summary>The body each made-up stop is on or around, as the made-up places have it; none for a station in open space.</summary>
    private static string? BodyOf(string stop) => stop switch
    {
        Lorville or Everus => "Hurston",
        Millers => "Arial",
        "Orison" => "Crusader",
        _ => null,
    };

    private static string ClassOf(string ship) => ship switch
    {
        Cutlass => CutlassClass,
        SuperHornet => SuperHornetClass,
        _ => ProspectorClass,
    };

    private static StoreRows History(DateOnly today)
    {
        var day = LocalCalendar.DayOf(today);
        var first = LocalCalendar.DayOf(new DateOnly(today.Year, today.Month, 1));
        var lastMonth = today.AddMonths(-1);
        var fifteenth = LocalCalendar.DayOf(new DateOnly(lastMonth.Year, lastMonth.Month, 15));
        var rows = new StoreRows(StoreTables.History);

        // The Super Hornet's contracts, for InterSec and the Bounty Hunters Guild, end at Orison, so that the Cutlass's
        // figures, the place earned most at and the last three runs stay as they were; one of the Guild's lost money.
        (string Activity, string Ship, string? Faction, string? Difficulty, string Day, string Stop, long Profit, double Hours, long RunningCosts)[] runs =
        [
            ("contract", Cutlass, Security, "hard", fifteenth, Lorville, 22_000, 1.0, 1_500),
            ("trade", Cutlass, null, null, fifteenth, "Orison", 8_450, 0.8, 700),
            ("mining", Prospector, null, null, fifteenth, Everus, 14_000, 1.0, 0),
            ("contract", SuperHornet, InterSec, "hard", fifteenth, "Orison", 24_000, 1.0, 0),
            ("contract", SuperHornet, Guild, "hard", fifteenth, "Orison", -4_000, 1.0, 0),
            ("contract", Cutlass, Security, "hard", first, Lorville, 30_000, 1.2, 1_200),
            ("contract", Cutlass, Security, "hard", first, Lorville, 26_000, 1.0, 0),
            ("contract", Cutlass, Covalex, "easy", first, Millers, 18_000, 1.0, 950),
            ("contract", SuperHornet, InterSec, "easy", first, "Orison", 12_000, 1.0, 0),
            ("contract", SuperHornet, Guild, "very_hard", first, "Orison", 30_000, 1.0, 0),
            ("mining", Prospector, null, null, first, Everus, 16_000, 1.0, 0),
            ("mining", Prospector, null, null, day, Everus, 25_000, 1.5, 800),
            ("contract", Cutlass, Security, "hard", day, Lorville, 12_400, 0.6, 2_000),
        ];
        for (var i = 0; i < runs.Length; i++)
        {
            var run = runs[i];
            rows.Add(StoreTables.Runs,
                i + 1L, 1L, run.Activity, run.Ship, ClassOf(run.Ship), run.Faction, run.Difficulty, run.Day, Month(run.Day), run.Stop, BodyOf(run.Stop),
                run.Profit + run.RunningCosts, 0L, run.RunningCosts, Math.Abs(run.Profit), run.Hours, (long)Math.Round(Math.Abs(run.Profit) / run.Hours),
                run.Activity == "contract" && run.Faction == Security ? 2L : 0L, Outcomes.Of(run.Profit));
        }

        // A helmet bought, its debit confirming the price, and a medpen whose item the store doesn't know and whose
        // price no debit confirmed; the Cutlass lost today on the last run, with no claim seen yet and a contract failed with it.
        rows.Add(StoreTables.Purchases, 1L, first, Month(first), Lorville, BodyOf(Lorville), "CenterMass_Lorville", "Helmet_Field", 1L, 3_000L);
        rows.Add(StoreTables.Purchases, 2L, day, Month(day), Lorville, BodyOf(Lorville), "CenterMass_Lorville", "crlf_consumable_healing_01", 2L, null);
        rows.Add(StoreTables.Losses, 1L, day, Month(day), Lorville, BodyOf(Lorville), Cutlass, CutlassClass, "combat", (long)runs.Length, null, 1L, 26_000L, 26_000L, StoreTables.No);

        rows.Add(StoreTables.OpenRuns, runs.Length + 1L, 1L, "contract", Security, "medium", day, 2_300L, 0L);
        rows.Add(StoreTables.Books, 1L, 2_300L, 45_000L, 0L, 3L);

        (string From, string To, string Day, double? Hydrogen)[] legs =
        [
            (Everus, Lorville, fifteenth, 0.10),
            (Lorville, Everus, fifteenth, 0.09),
            (Everus, Lorville, fifteenth, 0.14),
            (Lorville, Everus, fifteenth, 0.13),
            (Everus, GreenGlade, fifteenth, 0.05),
            (GreenGlade, Everus, fifteenth, 0.05),
            (Everus, Lorville, first, 0.12),
            (Lorville, Everus, first, 0.11),
            (Everus, Lorville, first, 0.11),
            (Lorville, Millers, first, 0.04),
            (Millers, Everus, first, 0.06),
            (Everus, Lorville, day, 0.12),
            (Lorville, Millers, day, null),
            (Millers, Everus, day, 0.11),
        ];
        for (var i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            var number = i + 1L;
            rows.Add(StoreTables.Legs,
                number, Cutlass, CutlassClass, leg.From, BodyOf(leg.From), leg.To, BodyOf(leg.To), leg.Day, Month(leg.Day),
                leg.Hydrogen, null, leg.Hydrogen is null ? "refilled on the way" : null, Version);
            rows.Add(StoreTables.Stops, number, number, leg.To, BodyOf(leg.To), Cutlass, CutlassClass, leg.Day, Month(leg.Day));
        }

        (string Ship, string Stop, string Kind, long Amount, string Day, bool AgainstRun)[] costs =
        [
            (Cutlass, Lorville, "fuel", 1_200, first, true),
            (Cutlass, Lorville, "repair", 4_200, first, false),
            (Prospector, Everus, "fuel", 800, day, true),
            (Cutlass, Lorville, "repair", 2_000, day, true),
            (Cutlass, Millers, "ammunition", 950, first, true),
            (Cutlass, Everus, "fuel", 600, day, false),
            (Cutlass, Lorville, "ammunition", 1_500, fifteenth, true),
            (Cutlass, Everus, "repair", 3_050, fifteenth, false),
            (Cutlass, "Orison", "fuel", 700, fifteenth, true),
        ];
        for (var i = 0; i < costs.Length; i++)
        {
            var cost = costs[i];
            rows.Add(StoreTables.RunningCosts,
                i + 1L, cost.Ship, ClassOf(cost.Ship), cost.Stop, BodyOf(cost.Stop), cost.Kind, cost.Amount, cost.Day, Month(cost.Day),
                cost.AgainstRun ? StoreTables.Yes : StoreTables.No);
        }

        ShipMonths(rows, runs.Select(r => (r.Ship, Month(r.Day), r.Profit, r.Hours)).ToList());
        Routes(rows, legs.Select(l => (l.From, l.To, l.Hydrogen)).ToList());
        return rows;
    }

    /// <summary>
    /// Each ship's month, worked out as the ledger does from the made-up runs and running costs; the hours flown are
    /// invented, a fifth more than the runs' hours, for the time flown between runs.
    /// </summary>
    private static void ShipMonths(StoreRows rows, List<(string Ship, string Month, long Profit, double Hours)> runs)
    {
        var costs = rows.Of(StoreTables.RunningCosts);
        var months = runs.Select(r => (r.Ship, r.Month)).Union(costs.Select(c => ((string)c[1]!, (string)c[8]!))).Order();
        foreach (var (ship, month) in months)
        {
            var mine = runs.Where(r => r.Ship == ship && r.Month == month).ToList();
            var paid = costs.Where(c => (string)c[1]! == ship && (string)c[8]! == month).ToList();
            var outside = paid.Where(c => (string)c[9]! == StoreTables.No).Sum(c => (long)c[6]!);
            var profit = mine.Sum(r => r.Profit);
            rows.Add(StoreTables.ShipMonths,
                ship, month, (long)mine.Count, Math.Abs(profit), paid.Sum(c => (long)c[6]!), outside, Math.Abs(profit - outside), Math.Round(mine.Sum(r => r.Hours) * 1.2, 1),
                Outcomes.Of(profit), Outcomes.Of(profit - outside));
        }
    }

    /// <summary>Each route one way in the Cutlass: its legs with a figure, those spoiled, and the spread from four legs, interpolated as the ledger's are.</summary>
    private static void Routes(StoreRows rows, List<(string From, string To, double? Hydrogen)> legs)
    {
        foreach (var route in legs.GroupBy(l => (l.From, l.To)).OrderBy(g => g.Key))
        {
            var used = route.Where(l => l.Hydrogen is not null).Select(l => l.Hydrogen!.Value).Order().ToList();
            double? Quantile(double q)
            {
                var position = q * (used.Count - 1);
                var below = (int)Math.Floor(position);
                var above = Math.Min(below + 1, used.Count - 1);
                return used[below] + ((used[above] - used[below]) * (position - below));
            }

            var spread = used.Count >= 4;
            rows.Add(StoreTables.Routes,
                Cutlass, route.Key.From, route.Key.To, (long)used.Count, (long)(route.Count() - used.Count),
                spread ? Quantile(0.5) : null, spread ? Quantile(0.25) : null, spread ? Quantile(0.75) : null);
        }
    }

    /// <summary>
    /// The player at Everus Harbor, seated as the pilot of the Cutlass with 40% hydrogen, its target Lorville, and the
    /// fuel for that trip from the made-up legs between the two: their median and most, from three legs; on two contracts, Crusader Security's and the Bounty Hunters Guild's;
    /// the log's moments: the crime stat raised 25 minutes ago and the player seen downed 12 minutes ago; and the fixed
    /// phrases' keys under the game's default bindings.
    /// </summary>
    private static StoreRows Now(StoreRows history, DateTimeOffset now)
    {
        const double inTank = 0.40;
        var rows = new StoreRows(StoreTables.Now);
        rows.Add(StoreTables.State, Everus, "Hurston", "Stanton", Cutlass, CutlassClass, StoreTables.Yes, inTank, null, Lorville, StoreTables.No, null, StoreTables.No);

        // The Cutlass's legs from Everus to Lorville that have a hydrogen figure and are not spoiled; five, so the median is the middle one.
        var used = history.Of(StoreTables.Legs)
            .Where(l => (string)l[1]! == Cutlass && (string)l[3]! == Everus && (string)l[5]! == Lorville && l[9] is double && l[11] is null)
            .Select(l => (double)l[9]!)
            .Order()
            .ToList();
        var usual = used.Count >= 3 ? used[used.Count / 2] : (double?)null;
        var most = used[^1];
        // The hydrogen's row alone, since no made-up leg has a quantum figure; the tank holds fuel after the most, so the
        // fuel is enough and nothing is short.
        if (inTank - most < 0)
        {
            throw new InvalidOperationException("The made-up trip is to leave fuel in the tank after the leg that used the most.");
        }

        rows.Add(StoreTables.TripFuel,
            Cutlass, Everus, Lorville, FuelKind.Hydrogen.Name, usual is null ? NowAdapter.FewLegsNote : null, StoreTables.Yes,
            (long)used.Count, usual, most, inTank, inTank - usual, inTank - most, null, null);

        // The invented player and ship, as the app writes them: the food is given the low band here, since no threshold
        // is set before #356. The log's moments are given as LogMomentsNow holds them, by their lines' times.
        var moments = new HeldMoments(now.AddMinutes(-CrimeStatRaisedMinutes), LogMomentsNow.Downed, now.AddMinutes(-WoundMinutes));
        var readings = new NowReadings(MadeUpWorld.Player, MadeUpWorld.Ship, new HydrogenNow(CutlassClass, Pilot: true, Landed: false, InTank: inTank, MinutesLeft: 23.4), moments);
        // The fixed phrases' keys under the game's default bindings, as the app gives them while the game is not running.
        using var log = new AppLog(TextWriter.Null, TimeProvider.System, profile: null);
        var defaults = ActionBindings.Merge(DefaultActions.All, new Dictionary<ActionId, PlayerRebind>(), log);
        var commands = new CommandKeys(PhraseList.Keys(PhraseTable.Commands, defaults), Players: false);
        var written = NowAdapter.Rows(new TripNow(null, false, null, null, null, null), places: null, records: null, readings, time: now, commands: commands);
        foreach (var table in new[] { StoreTables.Player, StoreTables.Ship, StoreTables.Warnings, StoreTables.Commands })
        {
            foreach (var row in written.Of(table))
            {
                if (table == StoreTables.Player)
                {
                    row[StoreTables.Player.Columns.Select(c => c.Name).ToList().IndexOf("food_band")] = "low";
                }

                rows.Add(table, row);
            }
        }

        // Two contracts held: the open run's, taken 42 minutes ago, and the Bounty Hunters Guild's, taken 15 minutes ago,
        // which is in no open run, since a run is open only once it has a cost (docs/ledger-runs.md).
        rows.Add(StoreTables.ContractsHeld, Security, "medium", 42.0);
        rows.Add(StoreTables.ContractsHeld, Guild, "hard", 15.0);
        return rows;
    }

    private static string Month(string day) => day[..7];

    /// <summary>
    /// The made-up universe's ships, each with invented figures and a stock loadout of the components below: the
    /// Cutlass, with a made-up maker's entry, and the Prospector the player flies, a stock Asgard and a paint of it, an
    /// Idris with much larger shields, and a Super Hornet with twice the Cutlass's shields and the Fierell, which the
    /// Tempest outpowers.
    /// </summary>
    private static readonly ExtractedShip[] Ships =
    [
        new("ANVL_Hornet_F7CM_Super", "Anvil F7C-M Super Hornet", true, "spaceship", "Anvil Aerospace", "Combat", "Heavy Fighter", 2, null, null, 7.6, 2.6, 14_400, 720, 25, 80, 210_000, ["SHLD_Medium", "SHLD_Medium", "POWR_Medium", "COOL_Medium", "COOL_Medium", "QDRV_Small"]),
        new(CutlassClass, Cutlass, true, "spaceship", "Drake Interplanetary", "Multi-Role", "Light Freight", 2, 46, null, 9.6, 2.5, 7_200, 360, 18, 30, 210_000, ["SHLD_Small", "SHLD_Small", "POWR_Small", "COOL_Small", "QDRV_Small"],
            "A made-up light freighter that its maker sells as cheap to keep flying, with a roomy hold and a tractor mount that militias and lone haulers favour."),
        new(ProspectorClass, Prospector, true, "spaceship", "MISC", "Industrial", "Mining", 1, null, 32, 5.4, 1.8, 3_600, 180, 12, 20, 210_000, ["SHLD_Small", "POWR_Small", "COOL_Small", "QDRV_Small"]),
        new("ANVL_Asgard", "Anvil Asgard", true, "spaceship", "Anvil Aerospace", "Combat", "Dropship", 2, 180, null, 15.6, 7.7, 14_400, 720, 25, 40, 210_000, ["SHLD_Medium", "SHLD_Medium", "POWR_Medium", "COOL_Medium", "QDRV_Small"]),
        new("ANVL_Asgard_Paint", "Anvil Asgard", false, "spaceship", "Anvil Aerospace", "Combat", "Dropship", 2, 180, null, 15.6, 7.7, 14_400, 720, 25, 40, 210_000, []),
        new("AEGS_Idris_P", "Aegis Idris-P", true, "spaceship", "Aegis Dynamics", "Combat", "Frigate", 28, 832, null, 270, 48, 2_160_000, 21_600, 300, 500, 160_000, ["SHLD_Capital", "SHLD_Capital", "SHLD_Capital", "POWR_Large", "POWR_Large", "COOL_Large", "COOL_Large", "QDRV_Large"]),
    ];

    /// <summary>The made-up components the ships carry, with invented stats, a size-2 military power plant no stock ship carries, and a helmet no blueprint makes.</summary>
    private static readonly ExtractedItem[] Items =
    [
        new("SHLD_Small", "Palisade", "Shield", 1, "C", "Civilian", "Seal Corporation", new(null, 2, 3_600, 180, 6, 3, null, null, null, null, null)),
        new("SHLD_Medium", "Bulwark", "Shield", 2, "B", "Military", "Gorgon Defender Industries", new(null, 3, 7_200, 360, 5, 2.5, null, null, null, null, null)),
        new("SHLD_Capital", "Rampart", "Shield", 4, "A", "Military", "Gorgon Defender Industries", new(null, 20, 720_000, 7_200, 10, 5, null, null, null, null, null)),
        new("POWR_Small", "Regulus", "PowerPlant", 1, "C", "Civilian", "Amon & Reese Co.", new(18, null, null, null, null, null, null, null, null, null, null)),
        new("POWR_Medium", "Fierell", "PowerPlant", 2, "B", "Industrial", "Juno Starwerk", new(25, null, null, null, null, null, null, null, null, null, null)),
        new("POWR_Medium_Mil", "Tempest", "PowerPlant", 2, "A", "Military", "Aegis Dynamics", new(32, null, null, null, null, null, null, null, null, null, null)),
        new("POWR_Large", "Maelstrom", "PowerPlant", 3, "A", "Military", "Aegis Dynamics", new(150, null, null, null, null, null, null, null, null, null, null)),
        new("COOL_Large", "Blizzard", "Cooler", 3, "A", "Military", "Aegis Dynamics", new(null, 12, null, null, null, null, 250, null, null, null, null)),
        new("COOL_Small", "Frost-Star", "Cooler", 1, "C", "Civilian", "J-Span", new(null, 2, null, null, null, null, 30, null, null, null, null)),
        new("COOL_Medium", "Glacier", "Cooler", 2, "B", "Industrial", "J-Span", new(null, 3, null, null, null, null, 40, null, null, null, null)),
        new("QDRV_Small", "Atlas", "QuantumDrive", 1, "C", "Civilian", "RSI", new(null, 2, null, null, null, null, null, 210_000, 4.6, 5.5, null)),
        new("QDRV_Large", "Yeager", "QuantumDrive", 3, "A", "Military", "Wei-Tek", new(null, 8, null, null, null, null, null, 160_000, 12, 20, null)),
        new("Helmet_Field", "Field Helmet", "Char_Armor_Helmet", null, null, null, null, null),
    ];

    /// <summary>
    /// The made-up blueprints: the Bulwark's and the Tempest's, which a Crusader Security bounty's pool gives, the
    /// Palisade's, which every player has, and the Atlas', whose way to get is not known; the resources their recipes
    /// take, and the ores and gem the rocks below hold.
    /// </summary>
    private static readonly BlueprintsResult Blueprints = new(
        [
            new("BP_Bulwark", "SHLD_Medium", 8.5, false, [new("Shell", "Quantanium", null, 0.08, null, 500, null), new("Frame", "Torite", null, 0.04, null, 0, null)]),
            new("BP_Tempest", "POWR_Medium_Mil", 15, false, [new("Core", "Quantanium", null, 0.12, null, 500, null), new("Casing", "Torite", null, 0.06, null, 0, null)]),
            new("BP_Palisade", "SHLD_Small", 4, true, [new("Shell", "Torite", null, 0.03, null, 0, null)]),
            new("BP_Atlas", "QDRV_Small", 12, false, [new("Core", "Quantanium", null, 0.1, null, 250, null), new("Housing", null, "SHLD_Small", null, 1, 0, null)]),
        ],
        [
            new("Raw_Quantainium", "Quantainium (Raw)", "Quantanium"), new("Quantanium", "Quantanium", null),
            new("Ore_Torite", "Torite (Ore)", "Torite"), new("Torite", "Torite", null), new("Gem_Hadanite", "Hadanite", null),
        ],
        [new("Pool_Security_Rewards", "BP_Bulwark"), new("Pool_Security_Rewards", "BP_Tempest")],
        0,
        0);

    /// <summary>
    /// The made-up contracts, factions and standings: a Crusader Security bounty from Sr. Contractor to Elite Contractor
    /// offered around Hurston and on Crusader, which gives the Bulwark's and the Tempest's pool, and two Covalex
    /// contracts around Hurston: a delivery up to Contractor, and a cargo run from Sr. Contractor, which a promotion opens.
    /// </summary>
    private static readonly ContractsResult Contracts = new(
        [
            new("CrusaderSecurity", Security, "A made-up security arm that keeps the lanes around its company's world clear of pirates and pays well for it."),
            new("Covalex", Covalex, "A made-up hauling company that contracts independent pilots who fly their own ships."),
        ],
        [new("FactionReputationScope", "Reputation")],
        [
            new("FactionReputationScope", "Rank0", "Neutral", 0), new("FactionReputationScope", "Rank2", "Contractor", 2_200),
            new("FactionReputationScope", "Rank3", "Sr. Contractor", 12_000), new("FactionReputationScope", "Rank6", "Elite Contractor", 95_250),
        ],
        [
            new("00000000-0000-4000-8000-000000000001", "CrusaderSecurity_Bounty_Hard", "Eliminate a Wanted Pilot", "Bounty", "CrusaderSecurity", "FactionReputationScope", "Rank3", "Rank6", 300, ["MissionLocality.Hurston", "Crusader"], [new("Pool_Security_Rewards", 0.25)]),
            new("00000000-0000-4000-8000-000000000002", "Covalex_Delivery_Local", "Local Delivery", "Delivery", "Covalex", "FactionReputationScope", "Rank0", "Rank2", 100, ["MissionLocality.Hurston"], []),
            new("00000000-0000-4000-8000-000000000003", "Covalex_Hauling_Priority", "Priority Cargo Run", "Hauling", "Covalex", "FactionReputationScope", "Rank3", "Rank6", 200, ["MissionLocality.Hurston"], []),
        ],
        [
            new("MissionLocality.Hurston", "Hurston"), new("MissionLocality.Hurston", "Lorville"), new("MissionLocality.Hurston", "EverusHarbor"),
            new("Crusader", "Crusader"),
        ],
        0,
        0,
        0);

    /// <summary>
    /// The made-up mining: Hurston's and Arial's providers, a Quantainium rock rare among Torite ones at both, so that no
    /// place is the best spot by the data, and a Hadanite deposit mined on foot, with the refining methods' words.
    /// </summary>
    private static readonly MiningResult Mining = new(
        [new("HPP_Hurston", "Hurston"), new("HPP_Arial", "Arial")],
        [
            new("HPP_Hurston", "ship", "Quantainium", 0.1), new("HPP_Hurston", "ship", "Torite", 0.9),
            new("HPP_Arial", "ship", "Quantainium", 0.05), new("HPP_Arial", "ship", "Torite", 0.95), new("HPP_Arial", "on foot", "Hadanite", 1),
        ],
        [
            new("Quantainium", "Quantainium (Raw)", [new("Raw_Quantainium", 0.057, 0.783), new("Ore_Torite", 0.05, 0.1)]),
            new("Torite", "Torite (Ore)", [new("Ore_Torite", 0.2, 0.6)]),
            new("Hadanite", "Hadanite Deposit", [new("Gem_Hadanite", 1, 1)]),
        ],
        [new("ProcessingType-SlowCareful", "Dinyx Solventation", "Slow", "Careful"), new("ProcessingType-FastWasteful", "XCR Reaction", "Fast", "Wasteful")],
        0,
        0,
        0);
}
