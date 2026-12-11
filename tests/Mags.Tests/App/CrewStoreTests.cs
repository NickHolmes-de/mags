using System.Globalization;
using Mags.App;
using Mags.Ledger;
using Mags.Logging;
using Mags.Places;
using Mags.Store.Queries;
using Mags.Store.Sqlite;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>
/// The crew member's store as the app fills it (docs/crew-member-store.md "The Tables"): <c>history</c> from a made-up ledger, <c>now</c> from a
/// made-up trip, and the places from a made-up store of places, each read back through a connection of its own, as the
/// queries' will read them; and the store built again when the ledger or the store of places changes.
/// </summary>
public sealed class CrewStoreTests : IDisposable
{
    private const string Ship = "DRAK_Cutlass_Black";
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    private static readonly PlaceIndex Places = new(new PlaceStore("LIVE", "made-up", "0.0", "0", T0,
    [
        new("Sys", "Made-Up System", PlaceKind.System, null, true, null, [], []),
        new("Planet", "Made-Up Planet", PlaceKind.Planet, "Sys", true, null, [], []),
        new("Moon", "Made-Up Moon", PlaceKind.Moon, "Planet", true, null, [], []),
        new("Port", "Made-Up Port", PlaceKind.Station, "Moon", true, null, ["refinery", "docking"], ["OOC_Port_A"]),
    ]));

    private readonly CrewStore _store = CrewStore.Open();

    public void Dispose() => _store.Dispose();

    [Fact]
    public void History_FromAMadeUpLedger_FillsEachTableWithTheLedgersFigures()
    {
        _store.Write(HistoryAdapter.Rows(Records(), TimeZoneInfo.Utc, Places));

        var session = Assert.Single(Read("SELECT number, day, month, hours, ended, version FROM history.sessions"));
        Assert.Equal([1L, "2026-11-02", "2026-11", 1.5, HistoryAdapter.CutShort, "4.10"], session);

        // The reward of 12,437 less the 500 paid at the first stop after the run's work ended.
        var run = Assert.Single(Read("SELECT number, session, activity, ship, ship_class, faction, day, month, stop, body, earnings, costs, running_costs, profit, hours, rate FROM history.runs"));
        Assert.Equal([1L, 1L, "contract", "Cutlass Black", Ship, "Crusader Security", "2026-11-02", "2026-11", "Made-Up Port", "Made-Up Moon", 12_437L, 0L, 500L, 11_937L], run[..14]);
        Assert.Equal(0.6, (double)run[14]!, 9);

        // The ledger's own rate, its profit over its hours.
        Assert.Equal(11_937 / 0.6, Convert.ToDouble(run[15], CultureInfo.InvariantCulture), 6);

        Assert.Empty(Read("SELECT * FROM history.open_runs"));

        Assert.Equal(
            [
                [1L, null, "2026-11-02", 12_437L, HistoryAdapter.InRunPlace, "contract", "earning", null],
                [null, null, "2026-11-02", -500L, HistoryAdapter.RunningCostPlace, null, null, "unknown"],
                [null, null, "2026-11-02", 1_000L, HistoryAdapter.UnplacedPlace, null, null, null],
            ],
            Read("SELECT run, open_run, day, amount, place, activity, part, cost_kind FROM history.entries ORDER BY number"));

        var cost = Assert.Single(Read("SELECT ship, ship_class, stop, body, kind, amount, day, month, against_run FROM history.running_costs"));
        Assert.Equal(["Cutlass Black", Ship, "Made-Up Port", "Made-Up Moon", "unknown", 500L, "2026-11-02", "2026-11", StoreTables.Yes], cost);
    }

    [Fact]
    public void History_TheLegsAndTheirArrivals_AreNamedThroughTheStoreOfPlaces_ElseAsTheLedgerKeepsThem()
    {
        _store.Write(HistoryAdapter.Rows(Records(), TimeZoneInfo.Utc, Places));

        var leg = Assert.Single(Read("SELECT number, ship, from_stop, from_body, to_stop, to_body, day, month, hydrogen, quantum, spoiled, version FROM history.legs WHERE to_stop = 'OOC_Port_B'"));
        Assert.Equal(["Cutlass Black", "Made-Up Port", "Made-Up Moon", "OOC_Port_B", null, "2026-11-02", "2026-11"], leg[1..8]);
        Assert.Equal(0.1, (double)leg[8]!, 9);
        Assert.Equal([null, null, "4.10"], leg[9..]);

        var arrival = Assert.Single(Read($"SELECT stop, body, ship, day FROM history.stops WHERE leg = {leg[0]}"));
        Assert.Equal(["OOC_Port_B", null, "Cutlass Black", "2026-11-02"], arrival);

        // With no store, every stop is as the ledger keeps it, and has no body.
        _store.Write(HistoryAdapter.Rows(Records(), TimeZoneInfo.Utc, places: null));
        Assert.Equal(["OOC_Port_A", null], Assert.Single(Read("SELECT stop, body FROM history.runs")));
    }

    [Fact]
    public void History_AWriteReplacesTheTables_AndAnEmptyLedgerEmptiesThem()
    {
        _store.Write(HistoryAdapter.Rows(Records(), TimeZoneInfo.Utc, Places));
        _store.Write(HistoryAdapter.Rows(Records(), TimeZoneInfo.Utc, Places));
        Assert.Single(Read("SELECT number FROM history.runs"));

        _store.Write(HistoryAdapter.Rows([], TimeZoneInfo.Utc, Places));

        // The books' one row says there is nothing open, kept apart or unlabelled; every other table is empty.
        foreach (var table in StoreTables.All.Where(t => t.Schema == StoreTables.History && t != StoreTables.Books))
        {
            Assert.Empty(Read($"SELECT * FROM history.{table.Name}"));
        }

        Assert.Equal([0L, 0L, 0L, 0L, 0L], Assert.Single(Read("SELECT * FROM history.books")));
    }

    [Fact]
    public void Now_ASeatedPilot_GivesWhereTheyAreTheShipItsFuelsAsSharesAndTheTarget()
    {
        var trip = new TripNow(Ship, Pilot: true, Stop: "OOC_Port_A", Target: "OOC_Port_A", Hydrogen: 0.4, Quantum: 0.7, Landed: true, HydrogenSeen: true);

        _store.Write(NowAdapter.Rows(trip, Places));

        var row = Assert.Single(Read("SELECT place, body, system, ship, ship_class, pilot, hydrogen, quantum, target, landed FROM now.state"));

        // The quantum fuel was never above 0 since the player sat down, so it is no reading (docs/ledger-legs.md "The Ship's Fuel").
        Assert.Equal(["Made-Up Port", "Made-Up Moon", "Made-Up System", "Cutlass Black", Ship, StoreTables.Yes, 0.4, null, "Made-Up Port", StoreTables.Yes], row);
    }

    [Fact]
    public void Now_OnFootWithNoStore_GivesTheRawStop_AndNothingKnownGivesNoRow()
    {
        _store.Write(NowAdapter.Rows(new TripNow(null, false, "OOC_Somewhere", null, 0.5, null, HydrogenSeen: true), places: null));
        Assert.Equal(["OOC_Somewhere", null, null, null, null, null, null], Assert.Single(Read("SELECT place, body, ship, pilot, hydrogen, target, landed FROM now.state")));

        _store.Write(NowAdapter.Rows(new TripNow(null, false, null, null, null, null), Places));
        Assert.Empty(Read("SELECT * FROM now.state"));
    }

    [Fact]
    public void Now_ChartsDated_IsAWordInTheRow_AndAloneStillGivesARow()
    {
        var trip = new TripNow(Ship, Pilot: true, Stop: "OOC_Port_A", Target: null, Hydrogen: null, Quantum: null);

        _store.Write(NowAdapter.Rows(trip, Places, chartsDated: true));
        Assert.Equal(StoreTables.Yes, Assert.Single(Read("SELECT charts_dated FROM now.state"))[0]);

        _store.Write(NowAdapter.Rows(trip, Places));
        Assert.Equal(StoreTables.No, Assert.Single(Read("SELECT charts_dated FROM now.state"))[0]);

        // With nothing else known, as while the game is not running, the row still says the charts may be out of date.
        _store.Write(NowAdapter.Rows(new TripNow(null, false, null, null, null, null), Places, chartsDated: true));
        Assert.Equal([null, null, StoreTables.Yes], Assert.Single(Read("SELECT place, ship, charts_dated FROM now.state")));
    }

    [Fact]
    public void Places_GivesEachPlaceWithWhatItIsOnItsBodyAndSystem_AndItsServices()
    {
        _store.Write(PlacesAdapter.Rows(Places));

        Assert.Equal(
            [
                [1L, "Made-Up System", "system", null, null, "Made-Up System"],
                [2L, "Made-Up Planet", "planet", 1L, "Made-Up Planet", "Made-Up System"],
                [3L, "Made-Up Moon", "moon", 2L, "Made-Up Moon", "Made-Up System"],
                [4L, "Made-Up Port", "station", 3L, "Made-Up Moon", "Made-Up System"],
            ],
            Read("SELECT number, name, kind, on_place, body, system FROM universe.places ORDER BY number"));
        Assert.Equal([[4L, "refinery"], [4L, "docking"]], Read("SELECT place, service FROM universe.place_services"));

        _store.Write(PlacesAdapter.Rows(null));
        Assert.Empty(Read("SELECT * FROM universe.places"));
    }

    [Fact]
    public void Places_TheDescription_LeavesOutEachSentenceWithADigit_AndIsNullWhereNothingIsLeft()
    {
        const string Stored = "A port. Built 40 years ago, it guards the moon. Its lights never dim.";
        var store = Places.Store;
        var described = new PlaceIndex(store with
        {
            Places = [.. store.Places.Select(p => p.Key == "Port" ? p with { Description = Stored } : p)],
        });

        _store.Write(PlacesAdapter.Rows(described));

        var row = Assert.Single(Read("SELECT description FROM universe.places WHERE name = 'Made-Up Port'"));
        Assert.Equal("A port. Its lights never dim.", row[0]);
        Assert.Equal(["Made-Up Moon", null], Assert.Single(Read("SELECT name, description FROM universe.places WHERE number = 3")));

        _store.Write(PlacesAdapter.Rows(new PlaceIndex(store with
        {
            Places = [.. store.Places.Select(p => p.Key == "Port" ? p with { Description = "Built 40 years ago." } : p)],
        })));
        Assert.Null(Assert.Single(Read("SELECT description FROM universe.places WHERE name = 'Made-Up Port'"))[0]);
    }

    [Fact]
    public void Places_AndWhereThePlayerIs_ReadWholeThroughTheViews_HoldNoMarkerNorEntityName()
    {
        var store = Places.Store;
        var marked = new PlaceIndex(store with
        {
            Branch = "MARKERBRANCH",
            Version = "MARKERVERSION",
            Build = "MARKERBUILD",
            Places = [.. store.Places.Select(p => p with
            {
                Key = "MARKERKEY_" + p.Key,
                Parent = p.Parent is null ? null : "MARKERKEY_" + p.Parent,
                Services = [.. p.Services, "MARKERAMENITY"],
            })],
        });
        _store.Write(PlacesAdapter.Rows(marked));
        _store.Write(NowAdapter.Rows(new TripNow(Ship, true, "OOC_Port_A", null, null, null, "UEE"), marked));
        using var connection = QueryViews.Open(_store.Databases);
        var tool = new StoreQueryTool(connection);

        foreach (var sql in new[] { "SELECT * FROM places", "SELECT * FROM now" })
        {
            var run = tool.Run(sql);
            Assert.Null(run.Refused);
            var sent = System.Text.Encoding.UTF8.GetString(run.Json.Span);
            Assert.Contains("Made-Up Port", sent, StringComparison.Ordinal);
            Assert.DoesNotContain("MARKER", sent, StringComparison.Ordinal);
            Assert.DoesNotContain("OOC_", sent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Now_TheJurisdiction_IsTheGamesName_CleanedAndCut_AndNullWithNone()
    {
        var long64 = "Ungoverned" + new string('x', 100);
        foreach (var entered in new[] { "People's Alliance", long64, null })
        {
            var trip = new TripNow(Ship, true, "OOC_Port_A", null, null, null, entered);
            _store.Write(NowAdapter.Rows(trip, Places));

            Assert.Equal(GameName.Of(entered)?.Text, Assert.Single(Read("SELECT jurisdiction FROM now.state"))[0]);
        }

        // A jurisdiction alone, with no place, ship or target, still gives a row.
        _store.Write(NowAdapter.Rows(new TripNow(null, false, null, null, null, null, "UEE"), Places));
        Assert.Equal("UEE", Assert.Single(Read("SELECT jurisdiction FROM now.state"))[0]);
    }

    [Fact]
    public void ADescription_IsCutAtThreeHundred_WhereANameIsCutAtSixtyFour()
    {
        var text = new string('x', 400);

        Assert.Equal(300, StoreQueryTool.Clean(text, new StoreColumn(StoreKind.Description), computed: false)!.Length);
        Assert.Equal(64, StoreQueryTool.Clean(text, new StoreColumn(StoreKind.Name), computed: false)!.Length);
    }

    [Fact]
    public void EveryColumn_ReadThroughSQLitesMetadata_HasItsKind()
    {
        _store.Write(HistoryAdapter.Rows(Records(), TimeZoneInfo.Utc, Places));
        using var reader = Reader();
        foreach (var table in StoreTables.All)
        {
            using var statement = reader.Prepare($"SELECT * FROM {table.Schema}.{table.Name}");
            for (var i = 0; i < statement.ColumnCount; i++)
            {
                var origin = Assert.IsType<SqliteColumnOrigin>(statement.ColumnOrigin(i));
                Assert.True(StoreTables.Kinds.ContainsKey($"{origin.Database}.{origin.Table}.{origin.Column}"), $"{origin.Table}.{origin.Column} has no kind");
            }
        }

        Assert.Equal(StoreTables.All.Sum(t => t.Columns.Count), StoreTables.Kinds.Count);
    }

    [Fact]
    public async Task Fill_BuildsHistoryAgainOnlyWhenTheLedgerOrTheStoreOfPlacesHasChanged()
    {
        var records = Records();
        var stamp = new FileStamp(100, T0.UtcDateTime);
        PlaceIndex? places = null;
        var reads = 0;
        using var fill = new StoreFill(
            CrewStore.Open(),
            _ =>
            {
                reads++;
                return Task.FromResult<IReadOnlyList<LedgerRecord>>(records);
            },
            () => stamp,
            TimeZoneInfo.Utc,
            () => places,
            () => new TripNow(null, false, null, null, null, null),
            action => action());
        var cancellation = TestContext.Current.CancellationToken;

        Assert.True(await fill.HistoryAsync(cancellation));
        Assert.False(await fill.HistoryAsync(cancellation));
        Assert.Equal(["OOC_Port_A"], Assert.Single(Read(fill, "SELECT stop FROM history.runs")));

        places = Places;
        Assert.True(await fill.HistoryAsync(cancellation));
        Assert.Equal(["Made-Up Port"], Assert.Single(Read(fill, "SELECT stop FROM history.runs")));

        records = [];
        stamp = stamp with { Length = 0 };
        Assert.True(await fill.HistoryAsync(cancellation));
        Assert.Empty(Read(fill, "SELECT * FROM history.runs"));
        Assert.Equal(3, reads);
    }

    [Fact]
    public async Task Fill_NowForTheBriefing_WritesTheState_WithoutReadingTheLedger()
    {
        var reads = 0;
        var trip = new TripNow(Ship, true, "OOC_Port_A", "OOC_Port_B", 0.5, null, HydrogenSeen: true);
        using var fill = new StoreFill(
            CrewStore.Open(),
            _ =>
            {
                reads++;
                return Task.FromResult<IReadOnlyList<LedgerRecord>>(Records());
            },
            () => default,
            TimeZoneInfo.Utc,
            () => Places,
            () => trip,
            action => action());

        await fill.NowAsync(TestContext.Current.CancellationToken, stateOnly: true);

        Assert.Equal(0, reads);
        Assert.Single(Read(fill, "SELECT place FROM now.state"));

        await fill.NowAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task Fill_BeforeAQuery_WritesWhetherTheChartsAreDatedAsItIsThen()
    {
        var dated = true;
        var trip = new TripNow(Ship, true, "OOC_Port_A", null, null, null);
        using var fill = new StoreFill(
            CrewStore.Open(),
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>([]),
            () => default,
            TimeZoneInfo.Utc,
            () => Places,
            () => trip,
            action => action(),
            chartsDated: () => dated);

        await fill.BeforeQueryAsync(TestContext.Current.CancellationToken);
        Assert.Equal(StoreTables.Yes, Assert.Single(Read(fill, "SELECT charts_dated FROM now.state"))[0]);

        dated = false;
        await fill.BeforeQueryAsync(TestContext.Current.CancellationToken);
        Assert.Equal(StoreTables.No, Assert.Single(Read(fill, "SELECT charts_dated FROM now.state"))[0]);
    }

    [Fact]
    public async Task Fill_BeforeAQuery_WritesNow_AndNeverThePlaces()
    {
        PlaceIndex? places = Places;
        var trip = new TripNow(Ship, true, "OOC_Port_A", null, 0.5, null, HydrogenSeen: true);
        using var fill = new StoreFill(
            CrewStore.Open(),
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>([]),
            () => default,
            TimeZoneInfo.Utc,
            () => places,
            () => trip,
            action => action());

        await fill.BeforeQueryAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["Made-Up Port", 0.5], Assert.Single(Read(fill, "SELECT place, hydrogen FROM now.state")));

        trip = trip with { Hydrogen = 0.25 };
        await fill.BeforeQueryAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["Made-Up Port", 0.25], Assert.Single(Read(fill, "SELECT place, hydrogen FROM now.state")));

        // The places are the universe's file's to load (PlacesStatus), so the fill leaves them empty.
        Assert.Empty(Read(fill, "SELECT * FROM universe.places"));
    }

    [Fact]
    public async Task Queries_MakeTheStoreFreshFirst_ThenReadItThroughTheViews_AndWithNoStoreSaySo()
    {
        StoreFill? opened = null;
        var trip = new TripNow(Ship, true, "OOC_Port_A", null, 0.5, null, HydrogenSeen: true);
        using var log = new AppLog(TextWriter.Null, TimeProvider.System, profile: null);
        using var queries = new StoreQueries(() => opened, log);
        var cancellation = TestContext.Current.CancellationToken;

        var none = await queries.RunAsync("SELECT stop FROM runs", cancellation);
        Assert.Equal(StoreQueryTool.NoStoreNote, none.Refused);

        using var fill = new StoreFill(
            CrewStore.Open(),
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(Records()),
            () => new FileStamp(100, T0.UtcDateTime),
            TimeZoneInfo.Utc,
            () => Places,
            () => trip,
            action => action());
        opened = fill;

        // Nothing was built before the query: it builds history and writes now first.
        var runs = await queries.RunAsync("SELECT stop, faction FROM runs", cancellation);
        Assert.Null(runs.Refused);
        Assert.Equal(["Made-Up Port", "Crusader Security"], runs.Names);

        trip = trip with { Hydrogen = 0.25 };
        var now = await queries.RunAsync("SELECT hydrogen_share FROM now", cancellation);
        Assert.Equal(["25%"], now.Allowed.Skip(1));

        var refused = await queries.RunAsync("SELECT * FROM history.entries", cancellation);
        Assert.Equal(QueryConnection.NotAllowed, refused.Refused);

        queries.Dispose();
        Assert.Equal(StoreQueryTool.NoStoreNote, (await queries.RunAsync("SELECT stop FROM runs", cancellation)).Refused);
    }

    /// <summary>
    /// A made-up session: a contract's reward in flight at Port A, a leg from Port A to Port B, a repair at Port A's
    /// stop, and a credit no rule places.
    /// </summary>
    private static List<LedgerRecord> Records()
    {
        var flying = Context(landed: false, hydrogen: null) with { Armistice = "outside" };
        var landed = Context(landed: true, hydrogen: null) with { Armistice = "inside" };
        return
        [
            Record(LedgerKinds.SessionStart, 0, null),
            Record(LedgerKinds.SessionInGame, 0, null),
            Record(LedgerKinds.Contract, 0, null) with { State = ContractStates.Tracked, Title = "Made-Up Job", Issuer = "Crusader Security" },
            Balance(0, 1_000, flying),
            Record(LedgerKinds.Quantum, 1, Context(false, null, "OOC_Port_A"), QuantumStates.Arrived),
            Balance(36, 13_437, flying),
            Record(LedgerKinds.Contract, 36, null) with { State = ContractStates.Completed, Title = "Made-Up Job", Issuer = "Crusader Security" },
            Record(LedgerKinds.Quantum, 60, Context(false, null, "OOC_Port_A"), QuantumStates.Arrived),
            Record(LedgerKinds.Landing, 61, Context(true, 0.9)),
            Balance(65, 12_937, landed),
            Record(LedgerKinds.Landing, 70, Context(false, 0.9)),
            Record(LedgerKinds.Quantum, 71, Context(false, null, "OOC_Port_B"), QuantumStates.Targeted),
            Record(LedgerKinds.Quantum, 72, Context(false, null, "OOC_Port_B"), QuantumStates.Arrived),
            Record(LedgerKinds.Landing, 75, Context(true, 0.8)),
            Balance(90, 13_937, landed),
        ];
    }

    private static LedgerContext Context(bool landed, double? hydrogen, string? destination = null) =>
        new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = Ship, Landed = landed, Power = true, Hydrogen = hydrogen, Destination = destination };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at, string? state = null) =>
        new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };

    private static LedgerRecord Balance(double minutes, long value, LedgerContext at) =>
        Record(LedgerKinds.Balance, minutes, at) with { Value = value };

    private List<object?[]> Read(string sql) => Read(_store.Databases, sql);

    private static List<object?[]> Read(StoreFill fill, string sql) => Read(fill.Databases, sql);

    private SqliteConnection Reader() => Reader(_store.Databases);

    /// <summary>A connection of its own with the store's databases attached by their schemas' names, as the queries' will have them.</summary>
    private static SqliteConnection Reader(IReadOnlyList<(string Schema, string Uri)> databases)
    {
        var reader = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Uri);
        foreach (var (schema, uri) in databases)
        {
            reader.Execute($"ATTACH '{uri}' AS {schema}");
        }

        return reader;
    }

    private static List<object?[]> Read(IReadOnlyList<(string Schema, string Uri)> databases, string sql)
    {
        using var reader = Reader(databases);
        using var statement = reader.Prepare(sql);
        var rows = new List<object?[]>();
        while (statement.Step())
        {
            var row = new object?[statement.ColumnCount];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = statement.Kind(i) switch
                {
                    SqliteValueKind.WholeNumber => statement.GetInt64(i),
                    SqliteValueKind.Real => statement.GetDouble(i),
                    SqliteValueKind.Null => null,
                    _ => statement.GetText(i),
                };
            }

            rows.Add(row);
        }

        return rows;
    }
}
