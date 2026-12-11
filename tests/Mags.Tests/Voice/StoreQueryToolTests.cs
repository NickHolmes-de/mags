using System.Globalization;
using System.Text;
using System.Text.Json;
using Mags.ConsoleCommands;
using Mags.Logging;
using Mags.Store.Queries;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

/// <summary>
/// A query's result shaped as a tool's result (docs/crew-member-query.md): each value cleaned or rounded by its kind, the bounds, and the
/// rule on the query's own numbers, over the made-up store.
/// </summary>
public sealed class StoreQueryToolTests : IDisposable
{
    private static readonly FixedTime Clock = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private const string Today = "2026-12-02";

    private readonly MadeUpStore _store = new(Clock);

    public void Dispose()
    {
        _store.Dispose();
        _logText.Dispose();
    }

    private StoreQueryRun Run(string sql)
    {
        var run = _store.Tool.Run(sql);
        Assert.Null(run.Refused);
        return run;
    }

    private static List<List<string?>> Rows(StoreQueryRun run)
    {
        using var json = JsonDocument.Parse(run.Json);
        return [.. json.RootElement.GetProperty("rows").EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetString()).ToList())];
    }

    private static string Cell(StoreQueryRun run) => Assert.Single(Assert.Single(Rows(run)))!;

    private static NumberCheck CheckOf(StoreQueryRun run)
    {
        var check = new NumberCheck();
        check.AllowValues(run.Allowed);
        check.AllowNames(run.Names);
        return check;
    }

    [Fact]
    public void APlainColumn_TakesItsTablesKind_ThroughAViewAndAnAlias()
    {
        // profit_auec is the view's name for history.runs.profit; "takings" has no unit, and "boat" names no name.
        var run = Run("SELECT profit_auec AS takings, ship AS boat FROM runs WHERE activity = 'trade'");

        Assert.Equal(["8,450", "Cutlass Black"], Assert.Single(Rows(run)));
        Assert.Equal(["Cutlass Black"], run.Names);
        Assert.DoesNotContain("Cutlass Black", run.Allowed);
    }

    [Theory]
    [InlineData("SELECT name, stock, shield_points, cargo_scu, quantum_speed_km_per_second, crew_count FROM ships WHERE name LIKE '%Asgard%' AND stock = 'yes'", "Anvil Asgard", "yes", "14,400", "180", "210,000", "2")]
    [InlineData("SELECT item, type, size, grade, item_count FROM stock_loadouts WHERE ship = 'Cutlass Black' AND type = 'Shield'", "Palisade", "Shield", "1", "C", "2")]
    [InlineData("SELECT component, shield_points, shield_regen_points_per_second, shield_downed_delay_seconds, power_draw_segments FROM components WHERE component = 'Bulwark'", "Bulwark", "7,200", "360", "5.0", "3")]
    [InlineData("SELECT component, coolant_units, spool_seconds FROM components WHERE type = 'Cooler' AND size = 2", "Glacier", "40", null)]
    [InlineData("SELECT item, manufacturer, blueprint_count FROM items WHERE item = 'Field Helmet'", "Field Helmet", null, "0")]
    [InlineData("SELECT item, type, craft_minutes, default_blueprint, contract_count FROM blueprints WHERE item = 'Bulwark'", "Bulwark", "Shield", "8.5", "no", "1")]
    [InlineData("SELECT contract_count FROM blueprints WHERE item = 'Atlas' AND default_blueprint = 'no'", "0")]
    [InlineData("SELECT slot, resource, part, amount_scu, part_count, least_quality, pick_count FROM recipe_parts WHERE item = 'Atlas' AND slot = 'Housing'", "Housing", null, "Palisade", null, "1", "0", null)]
    [InlineData("SELECT resource, amount_scu, least_quality FROM recipe_parts WHERE item = 'Bulwark' AND slot = 'Shell'", "Quantanium", "0.08", "500")]
    [InlineData("SELECT contract, kind, gives_reputation, blueprint_pool_count, system FROM contracts WHERE faction LIKE '%Covalex%' AND kind = 'Delivery'", "Local Delivery", "Delivery", "100", "0", "Stanton")]
    [InlineData("SELECT method, speed, yield FROM refining_methods WHERE speed = 'Slow'", "Dinyx Solventation", "Slow", "Careful")]
    [InlineData("SELECT resource, ore, place, mined_by FROM resource_sites WHERE ore = 'Hadanite'", null, "Hadanite", "Arial", "on foot")]
    public void AUniverseView_GivesItsColumns_EachByItsKind(string sql, params string?[] expected) =>
        Assert.Equal(expected, Assert.Single(Rows(Run(sql))));

    [Fact]
    public void ABlueprintsSources_AreItsContractsJoinedToTheSystemsOfTheirAreas_EachOnce()
    {
        // The bounty is offered in two areas of one system: one row.
        var run = Run("SELECT contract, kind, faction, ladder, min_standing, min_reputation, max_standing, max_reputation, system, pool_chance_share FROM blueprint_sources WHERE item LIKE '%Bulwark%'");

        Assert.Equal(
            ["Eliminate a Wanted Pilot", "Bounty", "Crusader Security", "Reputation", "Sr. Contractor", "12000", "Elite Contractor", "95250", "Stanton", "25%"],
            Assert.Single(Rows(run)));
    }

    [Fact]
    public void AResourcesSites_AreItsRocksJoinedToTheirProvidersPlaces()
    {
        var run = Run("SELECT resource, ore, place, body, system, mined_by, rock, least_share, most_share FROM resource_sites WHERE resource = 'Torite' ORDER BY place, rock");

        Assert.Equal(
            [
                ["Torite", "Torite (Ore)", "Arial", "Arial", "Stanton", "ship", "Quantainium (Raw)", "5%", "10%"],
                ["Torite", "Torite (Ore)", "Arial", "Arial", "Stanton", "ship", "Torite (Ore)", "20%", "60%"],
                ["Torite", "Torite (Ore)", "Hurston", "Hurston", "Stanton", "ship", "Quantainium (Raw)", "5%", "10%"],
                ["Torite", "Torite (Ore)", "Hurston", "Hurston", "Stanton", "ship", "Torite (Ore)", "20%", "60%"],
            ],
            Rows(run));
    }

    // A rock's share within its group at one place is never read, so that no place is compared by it (#495).
    [Theory]
    [InlineData("SELECT rock_share FROM resource_sites")]
    [InlineData("WITH resource_sites AS (SELECT rock_share FROM universe.provider_rocks) SELECT rock_share FROM resource_sites")]
    public void Run_RockShare_IsRefused(string sql)
    {
        var run = _store.Tool.Run(sql);

        Assert.NotNull(run.Refused);
        Assert.Empty(run.Allowed);
    }

    [Fact]
    public void Run_ProviderRocksRockThroughAViewsName_IsNotRefused()
    {
        // The control for Run_RockShare_IsRefused: the same expression reading the rock is allowed.
        Run("WITH resource_sites AS (SELECT rock FROM universe.provider_rocks) SELECT rock FROM resource_sites");
    }

    [Fact]
    public void AFactionsStandings_AreItsLaddersInOrder()
    {
        var run = Run("SELECT standing, min_reputation FROM standings WHERE faction = 'Covalex Shipping'");

        Assert.Equal([["Neutral", "0"], ["Contractor", "2200"], ["Sr. Contractor", "12000"], ["Elite Contractor", "95250"]], Rows(run));
    }

    [Fact]
    public void ThePlayersShip_JoinsNowOnShip()
    {
        Assert.Equal("46", Cell(Run("SELECT s.cargo_scu FROM ships s JOIN now n ON n.ship = s.ship")));
    }

    [Fact]
    public void AComparison_OfTwoShips_IsARatioNamedTimes()
    {
        var run = Run("SELECT i.shield_points / a.shield_points AS shields_times FROM ships i, ships a WHERE i.name LIKE '%Idris%' AND a.name LIKE '%Asgard%' AND a.stock = 'yes'");

        Assert.Equal("150.0", Cell(run));
    }

    [Fact]
    public void ARatio_OfTwoCounts_KeepsItsFractionWhenWrittenAsTheDescriptionSays()
    {
        var run = Run("SELECT a.power_segments * 1.0 / c.power_segments AS power_times FROM ships a, ships c WHERE a.name LIKE '%Asgard%' AND a.stock = 'yes' AND c.ship = 'Cutlass Black'");

        Assert.Equal("1.4", Cell(run));
    }

    [Fact]
    public void APlainColumn_ReadThroughAViewOfAnotherName_KeepsItsKind()
    {
        // stops.stop is history.legs.to_stop, a name.
        var run = Run($"SELECT stop AS somewhere FROM stops WHERE day = '{Today}' ORDER BY somewhere LIMIT 1");

        Assert.Equal(["Everus Harbor"], run.Names);
    }

    [Theory]
    [InlineData("SELECT sum(profit_auec) AS mined_auec FROM runs WHERE activity = 'mining'", "55,000")]
    [InlineData("SELECT pooled_rate(profit_auec, outcome, hours) AS mined_per_hour FROM runs WHERE activity = 'mining'", "15,700")]
    [InlineData("SELECT sum(hours) AS mined_hours FROM runs WHERE activity = 'mining'", "3.5")]
    [InlineData("SELECT max(hydrogen_share) AS most_share FROM legs", "14%")]
    [InlineData("SELECT count(*) AS legs_scu FROM legs", "14")]
    [InlineData("SELECT max(hours) / 7 AS hold_scu FROM runs", "0.21")]
    [InlineData("SELECT max(hours) / 3 AS hold_scu FROM runs", "0.5")]
    [InlineData("SELECT count(*) AS leg_count FROM legs", "14")]
    [InlineData("SELECT max(hours) AS longest_km FROM runs", "1.5 km")]
    [InlineData("SELECT max(hours) * 28123 AS fleet_shield_points FROM runs", "42,200")]
    [InlineData("SELECT max(hours) * 1001 AS fleet_regen_points_per_second FROM runs", "1,500")]
    [InlineData("SELECT max(hours) * 158876.2 AS fastest_km_per_second FROM runs", "238,000")]
    [InlineData("SELECT max(hours) * 4.6 AS longest_spool_seconds FROM runs", "6.9")]
    [InlineData("SELECT max(hours) * 4 AS fleet_power_segments FROM runs", "6")]
    [InlineData("SELECT max(hours) * 23.4 AS fleet_coolant_units FROM runs", "35")]
    [InlineData("SELECT max(hours) * 5.37 AS longest_craft_minutes FROM runs", "8.1")]
    [InlineData("SELECT max(hours) * 333.5 AS best_quality FROM runs", "500")]
    [InlineData("SELECT max(hours) * -127000 AS lost_reputation FROM runs", "-190500")]
    [InlineData("SELECT max(hours) * 1.4 AS shields_times FROM runs", "2.1")]
    [InlineData("SELECT max(hours) * 4 / 3 AS shields_times FROM runs", "2.0")]
    public void AComputedColumn_IsRoundedByItsNamesEnding(string sql, string expected) =>
        Assert.Equal(expected, Cell(Run(sql)));

    [Theory]
    [InlineData("SELECT lower(ship) AS ship_count FROM runs", "gave text")]
    [InlineData("SELECT sum(profit_auec) AS takings FROM runs", "has no unit")]
    public void AComputedColumn_WithTextOrNoUnit_IsAnError(string sql, string note)
    {
        var run = _store.Tool.Run(sql);

        Assert.Contains(note, run.Refused, StringComparison.Ordinal);
        Assert.Empty(run.Allowed);
        Assert.Empty(run.Names);
    }

    [Theory]
    [InlineData("SELECT place, price_auec FROM purchases WHERE place LIKE '%Lorville%'")]
    [InlineData("SELECT p.place FROM purchases p JOIN purchases q ON q.day = p.day")]
    [InlineData("SELECT day, runs, place FROM \"purchases\" WHERE shop = 'from runs, ships' -- from legs")]
    [InlineData("SELECT place FROM temp.purchases AS p WHERE p.day > '2026-11-01'")]
    public void AMissingColumn_InAQueryOfOneView_NamesThatViewsColumns(string sql)
    {
        var run = _store.Tool.Run(sql);

        Assert.EndsWith(
            "; purchases has day, month, stop, body, shop, item, item_class, item_count, price_auec",
            run.Refused,
            StringComparison.Ordinal);
        Assert.StartsWith("no such column: ", run.Refused, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SELECT place FROM purchases JOIN runs ON runs.day = purchases.day", "no such column: place")]
    [InlineData("SELECT place FROM purchases, runs", "no such column: place")]
    [InlineData("SELECT place FROM purchases p, runs AS r WHERE r.day = p.day", "no such column: place")]
    [InlineData("WITH t AS (SELECT ship FROM runs) SELECT profit_auec FROM t", "no such column: profit_auec")]
    [InlineData("SELECT x FROM (SELECT ship FROM runs)", "no such column: x")]
    [InlineData("SELEC ship FROM runs", "near \"SELEC\": syntax error")]
    [InlineData("SELECT ship FROM nowhere", "no such table: nowhere")]
    public void AnyOtherError_AndAMissingColumnOfTwoViews_IsAsSqliteGivesIt(string sql, string error) =>
        Assert.Equal(error, _store.Tool.Run(sql).Refused);

    [Fact]
    public void ViewColumns_AreEachViewsColumnsAsSqliteGivesThem()
    {
        foreach (var view in QueryViews.Names)
        {
            var rows = _store.Connection.Run($"SELECT * FROM {view} LIMIT 0", 1);

            Assert.Equal(rows.Columns.Select(c => c.Name), QueryViews.ViewColumns[view]);
        }
    }

    [Fact]
    public void AResult_HoldsAtMostTwentyRows_AndCountsThemAll()
    {
        // 14 legs by 14.
        var run = Run("SELECT a.leg, b.leg FROM legs a, legs b");

        Assert.Equal(StoreQueryTool.MostRows, Rows(run).Count);
        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal("196", json.RootElement.GetProperty("count").GetString());
        Assert.Equal("176", json.RootElement.GetProperty("more").GetString());
        Assert.Contains("196", run.Allowed);
        Assert.Contains("176", run.Allowed);
    }

    [Fact]
    public void AResult_LeavesOutRowsUntilItFitsItsBytes_AndKeepsOnlyTheirNames()
    {
        const string From = "FROM places a, places b WHERE a.place = 'Green Glade Station'";
        var all = int.Parse(Cell(Run($"SELECT count(*) AS row_count {From}")), System.Globalization.CultureInfo.InvariantCulture);
        var columns = string.Join(", ", Enumerable.Repeat("a.place", 32));
        var run = Run($"SELECT {columns} {From}");

        var kept = Rows(run).Count;
        Assert.InRange(kept, 1, StoreQueryTool.MostRows - 1);
        Assert.True(all > StoreQueryTool.MostRows);
        Assert.True(run.Json.Length <= StoreQueryTool.MostBytes);
        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal(all.ToString(System.Globalization.CultureInfo.InvariantCulture), json.RootElement.GetProperty("count").GetString());
        Assert.Equal((all - kept).ToString(System.Globalization.CultureInfo.InvariantCulture), json.RootElement.GetProperty("more").GetString());
        Assert.Equal(kept * 32, run.Names.Count);
    }

    [Theory]
    [InlineData("SELECT 50000 AS profit_auec")]
    [InlineData("SELECT -50000 AS profit_auec")]
    [InlineData("SELECT 50_000 AS profit_auec")]
    [InlineData("SELECT 5e4 AS profit_auec")]
    [InlineData("SELECT 0xC350 AS profit_auec")]
    [InlineData("SELECT CAST('50000' AS INTEGER) AS profit_auec")]
    [InlineData("SELECT CAST(X'3530303030' AS INTEGER) AS profit_auec")]
    [InlineData("SELECT 49999.6 AS profit_auec")]
    [InlineData("SELECT 0.5 AS left_share")]
    public void AComputedValue_TheQueryWrote_IsSentButNotAllowed(string sql)
    {
        var run = Run(sql);

        Assert.NotNull(Cell(run));
        Assert.Equal(["1"], run.Allowed);
        Assert.False(CheckOf(run).Passes($"You made {Cell(run)}."));
    }

    [Theory]
    [InlineData("SELECT CAST('5' || '0000' AS INTEGER) AS profit_auec")]
    [InlineData("SELECT CAST(5 || 0000 AS INTEGER) AS profit_auec")]
    [InlineData("SELECT CAST(X'35' || X'30303030' AS INTEGER) AS profit_auec")]
    public void AQuery_ThatJoinsText_AllowsNoComputedValueNorCount(string sql)
    {
        var run = Run(sql);

        Assert.NotNull(Cell(run));
        Assert.Empty(run.Allowed);
        Assert.False(CheckOf(run).Passes($"You made {Cell(run)}."));
    }

    [Fact]
    public void ATotalOverTwoViews_OfNoRows_IsZeroAndAllowed()
    {
        // The total as QuerySentence teaches it: COALESCE's 0 stands for "none", and no row matches either filter.
        var run = Run("SELECT (SELECT COALESCE(SUM(amount_auec), 0) FROM running_costs WHERE stop LIKE '%Nowhere%')"
            + " + (SELECT COALESCE(SUM(price_auec), 0) FROM purchases WHERE shop LIKE '%Nowhere%') AS spent_auec");

        Assert.Equal("0", Cell(run));
        Assert.True(CheckOf(run).Passes("You spent 0 there."));
    }

    [Theory]
    [InlineData("SELECT COALESCE(NULL, 50000) AS profit_auec", "50,000")]
    [InlineData("SELECT 0 AS profit_auec", "0")]
    [InlineData("SELECT COALESCE(NULL, 0 + 5) AS profit_auec", "5")]
    [InlineData("SELECT COALESCE(0, NULL) AS profit_auec", "0")]
    public void AFallbackOrZero_TheQueryWrote_IsNotAllowed(string sql, string sent)
    {
        var run = Run(sql);

        Assert.Equal(sent, Cell(run));
        Assert.False(CheckOf(run).Passes($"You made {sent}."));
    }

    [Fact]
    public void AComputedValue_TheStoreWorkedOut_IsAllowed()
    {
        var run = Run("SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining'");

        Assert.True(CheckOf(run).Passes("Mining made 55,000."));
    }

    [Fact]
    public void AComputedValue_EqualToAFilterTheQueryWrote_IsNotAllowed()
    {
        // The three mining runs are 3, 7 and 8: the count is 3, which the query wrote as a run's number.
        var run = Run("SELECT count(*) AS run_count, sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' OR run = 3");

        Assert.Equal(["3", "55,000"], Assert.Single(Rows(run)));
        Assert.False(CheckOf(run).Passes("You did 3 mining runs."));
        Assert.True(CheckOf(run).Passes("They made 55,000."));
    }

    [Fact]
    public void AColumnsName_AllowsNoNumber()
    {
        var run = Run("SELECT profit_auec AS \"50000_auec\" FROM runs WHERE activity = 'trade'");

        Assert.True(CheckOf(run).Passes("The trade run made 8,450."));
        Assert.False(CheckOf(run).Passes("The trade run made 50,000."));
    }

    [Fact]
    public void APlainColumn_FilteredOn_IsStillAllowed()
    {
        var run = Run($"SELECT DISTINCT day FROM stops WHERE day = '{Today}'");

        Assert.True(CheckOf(run).Passes($"You were out on {Today}."));
    }

    [Fact]
    public void ACount_FilteredOnADateWithItsNumber_IsStillAllowed()
    {
        // Two runs today, the 2nd: the date's day is no number the query wrote.
        var run = Run($"SELECT count(*) AS run_count FROM runs WHERE day = '{Today}'");

        Assert.Equal("2", Cell(run));
        Assert.True(CheckOf(run).Passes("You did 2 runs today."));
    }

    [Fact]
    public void ACount_EqualToItsLimit_IsStillAllowed()
    {
        // The three mining runs: a LIMIT of 3 bounds the rows and is no value the query wrote.
        var run = Run("SELECT activity, count(*) AS run_count FROM runs WHERE activity = 'mining' GROUP BY activity LIMIT 3 OFFSET 0");

        Assert.Equal(["mining", "3"], Assert.Single(Rows(run)));
        Assert.True(CheckOf(run).Passes("You did 3 mining runs."));
    }

    [Fact]
    public void ACount_OfASubqueryBoundByItsLimit_IsNotAllowed()
    {
        // The inner LIMIT sets the outer count, so 7 is a number the query wrote.
        var run = Run("SELECT count(*) AS profit_auec FROM (SELECT 1 FROM runs a, runs b LIMIT 7)");

        Assert.Equal(["7"], Assert.Single(Rows(run)));
        Assert.False(CheckOf(run).Passes("You made 7."));
    }

    [Theory]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 150")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 0x96")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT '150'")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT -1 OFFSET 46")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 46, 1000")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 100 + 50")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 300 / 2")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT (SELECT count(*) FROM legs) * 11 - 4")]
    public void ARowCount_TheQueryChose_IsSentButNotAllowed(string sql)
    {
        // 14 legs by 14 is 196 rows, cut to 150 by the bound or the offset: the model chose 150.
        var run = Run(sql);

        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal("150", json.RootElement.GetProperty("count").GetString());
        Assert.Equal("130", json.RootElement.GetProperty("more").GetString());
        Assert.False(CheckOf(run).Passes("You made 150."));
        Assert.False(CheckOf(run).Passes("You made 130."));
    }

    [Theory]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 500")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 500 OFFSET 0")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 0, 500;")]
    public void ARowCount_UnderABoundItDidNotReach_IsAllowed(string sql)
    {
        var run = Run(sql);

        Assert.True(CheckOf(run).Passes("That's 196 pairs, 176 more than shown."));
    }

    [Fact]
    public void TheRowsNotSent_EqualToANumberTheQueryWrote_AreNotAllowed()
    {
        // 196 rows, 20 sent: the 176 not sent is a number the query wrote, though the count is not.
        var run = Run("SELECT a.leg FROM legs a, legs b WHERE a.leg <> 176");

        Assert.True(CheckOf(run).Passes("That's 196 pairs."));
        Assert.False(CheckOf(run).Passes("There are 176 more."));
    }

    [Theory]
    [InlineData("SELECT x FROM t LIMIT 5", new[] { 5d }, false)]
    [InlineData("SELECT x FROM t LIMIT 5;", new[] { 5d }, false)]
    [InlineData("SELECT x FROM t limit 5 offset 10", new[] { 5d, 10d }, true)]
    [InlineData("SELECT x FROM t LIMIT 5 OFFSET 0", new[] { 0d, 5d }, false)]
    [InlineData("SELECT x FROM t LIMIT 10, 5", new[] { 5d, 10d }, true)]
    [InlineData("SELECT x FROM t LIMIT 0, 5", new[] { 0d, 5d }, false)]
    [InlineData("SELECT x FROM t LIMIT 2 + 3", new double[0], true)]
    [InlineData("SELECT x FROM t LIMIT length('abc')", new double[0], true)]
    [InlineData("SELECT x FROM t LIMIT '5'", new double[0], true)]
    [InlineData("SELECT x FROM t LIMIT -1", new double[0], true)]
    [InlineData("SELECT x FROM t WHERE y IN (1, 2) LIMIT 4", new[] { 4d }, false)]
    [InlineData("SELECT count(*) FROM (SELECT x FROM t LIMIT 5 OFFSET 2)", new double[0], false)]
    [InlineData("WITH c AS (SELECT x FROM t LIMIT 2 + 3) SELECT count(*) FROM c LIMIT 1", new[] { 1d }, false)]
    [InlineData("SELECT x FROM t LIMIT 5 OFFSET (SELECT 3)", new[] { 5d }, true)]
    [InlineData("SELECT x FROM t ORDER BY (x + 1) LIMIT 5 OFFSET 2", new[] { 2d, 5d }, true)]
    public void QueryNumbers_KeepsTheOuterBoundsApart(string sql, double[] bounds, bool chosen)
    {
        var written = QueryNumbers.Of(sql);

        Assert.Equal(bounds.Order(), written.Bounds.Order());
        Assert.Equal(chosen, written.CountChosen);
    }

    [Theory]
    [InlineData("SELECT x FROM t LIMIT 5", new double[0])]
    [InlineData("SELECT x FROM t limit 5 offset 10", new double[0])]
    [InlineData("SELECT x FROM t LIMIT 10, 5", new double[0])]
    [InlineData("SELECT x FROM t LIMIT /* n */ 5", new double[0])]
    [InlineData("SELECT x FROM t LIMIT 2 + 3", new[] { 2d, 3d })]
    [InlineData("SELECT x FROM t LIMIT -5", new[] { 5d })]
    [InlineData("SELECT x FROM t WHERE y = 5 LIMIT 5", new[] { 5d })]
    [InlineData("SELECT 5, x FROM t LIMIT 5", new[] { 5d })]
    [InlineData("SELECT \"limit\" FROM t WHERE y = 7", new[] { 7d })]
    [InlineData("SELECT x FROM t WHERE y IN (1, 2) LIMIT 4", new[] { 1d, 2d })]
    [InlineData("SELECT count(*) FROM (SELECT x FROM t LIMIT 5)", new[] { 5d })]
    [InlineData("WITH c AS (SELECT x FROM t LIMIT 0, 5) SELECT count(*) FROM c LIMIT 1", new[] { 0d, 5d })]
    [InlineData("SELECT x FROM t LIMIT 50 /* c */ - 3", new[] { 50d, 3d })]
    [InlineData("SELECT 50000", new[] { 50000d })]
    [InlineData("SELECT -50000", new[] { 50000d })]
    [InlineData("SELECT 1.5e3, .25, 7.", new[] { 1500d, 0.25, 7d })]
    [InlineData("SELECT 50_000, 0xC350, 0x_10", new[] { 50000d, 16d })]
    [InlineData("SELECT x -- 12\n FROM t /* 34 */ WHERE y = 5", new[] { 5d })]
    [InlineData("SELECT t1.a FROM t1, b2c", new double[0])]
    [InlineData("SELECT 'a 12 b', \"col 34\", [56], `78`", new[] { 12d, 34d, 56d, 78d })]
    [InlineData("SELECT 'it''s 9'", new[] { 9d })]
    [InlineData("WHERE day = '2026-12-03' AND month = '2026-11'", new[] { 2026d })]
    [InlineData("SELECT X'3530303030', x'31'", new[] { 50000d, 1d })]
    [InlineData("SELECT max(x) FROM t", new double[0])]
    [InlineData("SELECT '12", new[] { 12d })]
    [InlineData("SELECT d, count(*) AS n FROM t GROUP BY d ORDER BY CASE d WHEN 'easy' THEN 1 ELSE 2 END", new double[0])]
    [InlineData("SELECT x FROM t WHERE y = 3 order /* c */ by abs(x - 4), '5' DESC LIMIT 6", new[] { 3d })]
    [InlineData("SELECT x FROM t ORDER BY 2; SELECT 7", new[] { 7d })]
    [InlineData("SELECT x FROM (SELECT x FROM t ORDER BY 7 LIMIT 2)", new[] { 7d, 2d })]
    [InlineData("WITH c AS (SELECT x FROM t ORDER BY 7) SELECT x FROM c ORDER BY 8", new[] { 7d })]
    [InlineData("SELECT row_number() OVER (ORDER BY 9) AS n FROM t", new[] { 9d })]
    [InlineData("SELECT \"order\" FROM t WHERE y = 7", new[] { 7d })]
    [InlineData("SELECT COALESCE(SUM(x), 0) FROM t", new double[0])]
    [InlineData("SELECT ifnull(x, 0.0), Coalesce(x, /* c */ 0 -- d\n) FROM t", new double[0])]
    [InlineData("SELECT (SELECT COALESCE(SUM(x), 0) FROM a WHERE y = 3) + (SELECT COALESCE(SUM(z), 0) FROM b)", new[] { 3d })]
    [InlineData("SELECT x FROM t ORDER BY COALESCE(x, 0)", new double[0])]
    [InlineData("SELECT COALESCE(x, 50000) FROM t", new[] { 50000d })]
    [InlineData("SELECT COALESCE(x, 0 + 5) FROM t", new[] { 0d, 5d })]
    [InlineData("SELECT COALESCE(0, x) FROM t", new[] { 0d })]
    [InlineData("SELECT COALESCE(x, (0)) FROM t", new[] { 0d })]
    [InlineData("SELECT COALESCE(x, -0) FROM t", new[] { 0d })]
    [InlineData("SELECT max(x, 0) FROM t", new[] { 0d })]
    [InlineData("SELECT COALESCE(max(x, 0), 0) FROM t", new[] { 0d })]
    [InlineData("SELECT COALESCE(NULL, 0)", new double[0])]
    [InlineData("SELECT 0 AS profit_auec", new[] { 0d })]
    public void QueryNumbers_ReadsTheNumbersTheSqlWrites(string sql, double[] expected)
    {
        var written = QueryNumbers.Of(sql);

        Assert.Equal(expected.Order(), written.Sizes.Order());
        Assert.False(written.Joins);
    }

    [Fact]
    public void AQuartile_OverThreeRuns_IsNull_AndTheResultHoldsNoHalf()
    {
        // The three mining runs: 14,000, 16,000 and 16,700 an hour (#432).
        var run = Run("SELECT percentile_cont(rate_per_hour, 0.25) AS low_per_hour, percentile_cont(rate_per_hour, 0.75) AS high_per_hour FROM runs WHERE activity = 'mining'");

        Assert.Equal([null, null], Assert.Single(Rows(run)));
        using var json = JsonDocument.Parse(run.Json);
        Assert.False(json.RootElement.TryGetProperty("middle_half", out _));
        Assert.Equal(StoreQueryTool.TooFewNote, json.RootElement.GetProperty("note").GetString());
        Assert.False(CheckOf(run).Passes("The middle half of your runs."));
    }

    [Theory]
    [InlineData("SELECT median(rate_per_hour) AS usual_per_hour FROM runs WHERE activity = 'mining'")]
    [InlineData("SELECT percentile_cont(rate_per_hour, 0.25) AS low_per_hour FROM runs WHERE activity = 'none'")]
    [InlineData("SELECT percentile_cont(rate_per_hour, 0.25) AS low_per_hour FROM runs WHERE activity = 'contract'")]
    [InlineData("SELECT activity, percentile_cont(rate_per_hour, 0.25) AS low_per_hour FROM runs GROUP BY activity HAVING count(*) > 3")]
    public void TheTooFewNote_IsOnlyWhereASpreadHadSomeRowsButTooFew(string sql)
    {
        using var json = JsonDocument.Parse(Run(sql).Json);

        Assert.False(json.RootElement.TryGetProperty("note", out _));
    }

    private static string? NoteOf(StoreQueryRun run)
    {
        using var json = JsonDocument.Parse(run.Json);
        return json.RootElement.TryGetProperty("note", out var note) ? note.GetString() : null;
    }

    [Theory]
    [InlineData("SELECT name, power_segments FROM ships WHERE name LIKE '%Tempest%'", "ship", "components and items hold it: query them")]
    [InlineData("SELECT ship FROM ships WHERE name like '%tempest%' AND stock = 'yes'", "ship", "components and items hold it: query them")]
    [InlineData("SELECT component FROM components WHERE component LIKE '%Field Helmet%'", "component", "items holds it: query it")]
    [InlineData("SELECT item FROM items WHERE item LIKE '%Idris%'", "item", "ships holds it: query it")]
    [InlineData("SELECT a.name FROM ships a, ships b WHERE a.name LIKE '%Nowhere%' OR b.name LIKE '%Tempest%'", "ship", "components and items hold it: query them")]
    [InlineData("SELECT s.name FROM ships s JOIN items i ON i.item = s.name WHERE s.name LIKE '%Bulwark%'", "ship", "components and items hold it: query them")]
    [InlineData("SELECT a.name FROM components c, ships a WHERE a.name LIKE '%Tempest%'", "ship", "components and items hold it: query them")]
    public void ANameNotInTheViewRead_IsNoted_WithTheViewsThatHoldIt(string sql, string read, string holding)
    {
        // A name said without its kind is looked for in whichever view the model guesses (#493).
        var run = Run(sql);

        Assert.Empty(Rows(run));
        Assert.Equal($"no row: no {read} has that name, but {holding} before answering", NoteOf(run));
    }

    [Theory]
    [InlineData("SELECT component FROM components WHERE component LIKE '%Tempest%'")]
    [InlineData("SELECT name FROM ships WHERE name LIKE '%Nowhere At All%'")]
    [InlineData("SELECT name FROM ships WHERE name = 'Tempest'")]
    [InlineData("SELECT ship FROM runs WHERE ship LIKE '%Tempest%'")]
    [InlineData("SELECT name FROM ships WHERE name LIKE '%Tempest'' OR 1=1 --%'")]
    [InlineData("SELECT item FROM items WHERE item LIKE '%Tempest%' AND type = 'Cooler'")]
    [InlineData("SELECT name FROM ships WHERE manufacturer LIKE '%Aegis%' AND cargo_scu > 5000")]
    [InlineData("SELECT name FROM ships WHERE name NOT LIKE '%Tempest%' AND cargo_scu > 5000")]
    [InlineData("SELECT name FROM ships WHERE name LIKE '%Tempest%' ESCAPE '!'")]
    [InlineData("SELECT item FROM stock_loadouts WHERE item LIKE '%Idris%'")]
    public void ANameNote_IsOnlyWhereAQueryOfANamesViewFoundNoRowAndAnotherHoldsTheName(string sql)
    {
        // A query that found the name, a name no view holds, one matched without LIKE, a view of the player's own, a
        // pattern whose doubled quote stays inside the lookup's literal, a view read that holds the name but gave no
        // row for another filter, a pattern on a column not a name's, NOT LIKE, ESCAPE, and a name's column of a view
        // not among the three.
        Assert.Null(NoteOf(Run(sql)));
    }

    [Fact]
    public void ANameNote_HoldsNoNumber_SoThatTheNumberCheckIsUnchanged() =>
        Assert.Empty(NumberCheck.Numbers(StoreQueryTool.ElsewhereNote("ships", ["components", "items"])));

    [Fact]
    public void AQuartile_OverFourRunsOrMore_SaysTheSpreadInWords_SoThatHalfPasses()
    {
        var run = Run("SELECT percentile_cont(rate_per_hour, 0.25) AS low_per_hour, percentile_cont(rate_per_hour, 0.75) AS high_per_hour FROM runs WHERE activity = 'contract'");

        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal(StoreQueryTool.MiddleHalf, json.RootElement.GetProperty("middle_half").GetString());
        var (low, high) = (Rows(run)[0][0], Rows(run)[0][1]);
        Assert.True(CheckOf(run).Passes($"The middle half of your contracts make between {low} and {high} aUEC an hour."));
    }

    [Theory]
    [InlineData("SELECT low_hydrogen_share, high_hydrogen_share FROM routes WHERE from_stop LIKE 'Everus%' AND to_stop = 'Lorville'", true)]
    [InlineData("SELECT high_hydrogen_share FROM routes WHERE from_stop = 'Lorville' AND to_stop LIKE 'Everus%'", false)]
    [InlineData("SELECT usual_hydrogen_share, leg_count FROM routes WHERE from_stop LIKE 'Everus%' AND to_stop = 'Lorville'", false)]
    [InlineData("SELECT median(rate_per_hour) AS usual_per_hour FROM runs", false)]
    [InlineData("SELECT percentile_cont(rate_per_hour, 0.5) AS usual_per_hour FROM runs", false)]
    [InlineData("SELECT count(*) AS run_count FROM runs WHERE rate_per_hour > (SELECT percentile_cont(rate_per_hour, 0.75) FROM runs)", false)]
    [InlineData("SELECT activity, percentile_cont(rate_per_hour, 0.25) AS low_per_hour FROM runs GROUP BY activity HAVING count(*) > 3", true)]
    public void ARoutesQuartiles_SayTheSpreadInWords_OnlyWhenTheResultHoldsOne(string sql, bool middleHalf)
    {
        // Everus Harbor to Lorville has five legs; Lorville to Everus Harbor three, with no spread.
        var run = Run(sql);

        Assert.Equal(middleHalf, Encoding.UTF8.GetString(run.Json.Span).Contains("\"middle_half\"", StringComparison.Ordinal));
        Assert.Equal(middleHalf, run.Allowed.Contains(StoreQueryTool.MiddleHalf));
    }

    [Theory]
    [InlineData("SELECT 49999 + 1 AS profit_auec", true)]
    [InlineData("SELECT sum(profit_auec)-500 AS profit_auec FROM runs", true)]
    [InlineData("SELECT hydrogen_share * 100 AS left_share FROM now", true)]
    [InlineData("SELECT 2 * sum(hours) AS hours FROM runs", true)]
    [InlineData("SELECT profit_auec / 2.0 AS half_auec FROM runs", true)]
    [InlineData("SELECT -50000 AS profit_auec", false)]
    [InlineData("SELECT x FROM t WHERE y > -5", false)]
    [InlineData("SELECT sum(profit_auec) - sum(running_costs_auec) AS profit_auec FROM runs", false)]
    [InlineData("SELECT percentile_cont(hours, 0.25) AS hours FROM runs LIMIT 1", false)]
    [InlineData("SELECT x FROM t WHERE day = '2026-12-01' -- 5 + 5\n", false)]
    [InlineData("SELECT x FROM t /* 1 * 2 */ LIMIT 3", false)]
    [InlineData("SELECT x FROM t ORDER BY x * 2 - 1", true)]
    public void QueryNumbers_FindsArithmeticBesideANumberItWrote(string sql, bool arithmetic) =>
        Assert.Equal(arithmetic, QueryNumbers.Of(sql).Arithmetic);

    [Theory]
    [InlineData("SELECT 49999 + 1 AS profit_auec", StoreQueryTool.ArithmeticOnItsNumbers)]
    [InlineData("SELECT avg(rate_per_hour) AS rate_per_hour FROM runs", StoreQueryTool.AverageOfRates)]
    [InlineData("SELECT AVG( r.rate_per_hour ) AS rate_per_hour FROM runs r", StoreQueryTool.AverageOfRates)]
    [InlineData("SELECT avg(profit_auec / hours) AS rate_per_hour FROM runs", StoreQueryTool.AverageOfRates)]
    [InlineData("SELECT avg(hours) AS hours, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs", null)]
    public void Unguarded_NamesWhatTheGuardsCantSee(string sql, string? named) =>
        Assert.Equal(named, StoreQueryTool.Unguarded(sql));

    [Theory]
    [InlineData("SELECT 'a' || 'b'", true)]
    [InlineData("SELECT 'a||b', \"c||d\" -- ||\n /* || */", false)]
    [InlineData("SELECT x FROM t ORDER BY 'a' || x", false)]
    public void QueryNumbers_FindsAJoinOutsideStringsAndComments(string sql, bool joins) =>
        Assert.Equal(joins, QueryNumbers.Of(sql).Joins);

    [Theory]
    [InlineData("SELECT d FROM t ORDER BY CASE d WHEN 'easy' THEN 1 ELSE 2 END", new[] { 1d, 2d }, false, false)]
    [InlineData("SELECT d FROM t ORDER BY abs(x - 50000) LIMIT 1", new[] { 50000d }, false, true)]
    [InlineData("SELECT d FROM t ORDER BY 'a' || '5', '2026-11'", new[] { 5d, 2026d }, true, false)]
    [InlineData("SELECT d FROM (SELECT d FROM t ORDER BY 7 LIMIT 1) ORDER BY 8", new[] { 8d }, false, false)]
    public void QueryNumbers_KeepsTheOuterOrderByApart(string sql, double[] ordered, bool joins, bool bounded)
    {
        var written = QueryNumbers.Of(sql);

        Assert.Equal(ordered.Order(), written.Ordered.Order());
        Assert.Equal(joins, written.OrderingJoins);
        Assert.False(written.Joins);
        Assert.Equal(bounded, written.Bounded);
        Assert.Empty(written.Dates);
    }

    [Theory]
    [InlineData("SELECT activity, count(*) AS run_count FROM runs GROUP BY activity ORDER BY abs(count(*) - 3)", true)]
    [InlineData("SELECT activity, count(*) AS run_count FROM runs GROUP BY activity ORDER BY abs(count(*) - 3) LIMIT 1", false)]
    [InlineData("SELECT activity, count(*) AS run_count FROM runs GROUP BY activity ORDER BY abs(count(*) - CAST('3' || '' AS INTEGER)) LIMIT 1", false)]
    public void AComputedValue_EqualToANumberOfTheOuterOrderBy_IsAllowedOnlyWhenTheOrderPicksNoRow(string sql, bool allowed)
    {
        // The three mining runs: under a LIMIT the order picks the row whose count is 3 (#552).
        Assert.Equal(allowed, CheckOf(Run(sql)).Passes("You have 3 mining runs."));
    }

    [Theory]
    [InlineData("SELECT x FROM t LIMIT 3", 3L)]
    [InlineData("select x from t limit 3;", 3L)]
    [InlineData("SELECT x FROM t LIMIT /* n */ 3 -- last", 3L)]
    [InlineData("SELECT x FROM t LIMIT 21", 21L)]
    [InlineData("SELECT x FROM t LIMIT 0x3", 3L)]
    [InlineData("SELECT x FROM t LIMIT 3 OFFSET 0", null)]
    [InlineData("SELECT x FROM t LIMIT 0, 3", null)]
    [InlineData("SELECT x FROM t LIMIT 1 + 2", null)]
    [InlineData("SELECT x FROM t LIMIT -3", null)]
    [InlineData("SELECT x FROM t LIMIT '3'", null)]
    [InlineData("SELECT x FROM t LIMIT (3)", null)]
    [InlineData("SELECT x FROM t LIMIT (SELECT 3)", null)]
    [InlineData("SELECT x FROM t LIMIT 2.5", null)]
    [InlineData("SELECT count(*) FROM (SELECT x FROM t LIMIT 3)", null)]
    [InlineData("SELECT x FROM t", null)]
    public void QueryNumbers_GivesTheOuterLimit_OnlyWhenItIsOneBareLiteral(string sql, long? limit) =>
        Assert.Equal(limit, QueryNumbers.Of(sql).Limit);

    [Theory]
    [InlineData("SELECT x FROM t WHERE month = '2026-11'", new[] { "2026-11" })]
    [InlineData("SELECT x FROM t WHERE day BETWEEN '2026-11-01' AND '2026-11-30'", new[] { "2026-11-01", "2026-11-30" })]
    [InlineData("SELECT x FROM t WHERE month = '2026-11' -- or '2026-10'\n /* '2026-09' */", new[] { "2026-11" })]
    [InlineData("SELECT x AS \"2026-10\", y AS [2026-09], z AS `2026-08`, X'323032362D3037' FROM t", new string[0])]
    [InlineData("SELECT x FROM t WHERE day = '2026-02-30' OR month = '2026-13'", new string[0])]
    [InlineData("SELECT x FROM t WHERE note = '12026-11' OR note = '2026-11-3x' OR note = 'v2026-1'", new string[0])]
    [InlineData("SELECT x FROM t WHERE y = 2026", new string[0])]
    [InlineData("SELECT x FROM t ORDER BY day = '2026-11-03'", new string[0])]
    public void QueryNumbers_GivesTheDatesItsStringsWrite_Whole(string sql, string[] dates) =>
        Assert.Equal(dates.Order(), QueryNumbers.Of(sql).Dates.Order());

    [Fact]
    public void AQueryOfLimit3_AllowsThree_AsAnInputOfTheCall()
    {
        var check = new NumberCheck();
        check.AllowInputs(new SqlQueryCall("id", "SELECT activity FROM runs ORDER BY run DESC LIMIT 3"));

        Assert.True(check.Passes("Your last three runs."));
        Assert.True(check.Passes("Your last 3 runs."));
        Assert.False(check.Passes("Your last four runs."));
    }

    [Theory]
    [InlineData("SELECT activity FROM runs LIMIT 21", "Your last twenty-one runs.")]
    [InlineData("SELECT activity FROM runs LIMIT 21", "Your last 21 runs.")]
    [InlineData("SELECT activity FROM runs LIMIT 1 + 2", "Your last three runs.")]
    [InlineData("SELECT activity FROM runs LIMIT 3 OFFSET 0", "Your last three runs.")]
    [InlineData("SELECT count(*) AS run_count FROM (SELECT run FROM runs LIMIT 3)", "Your last three runs.")]
    [InlineData("SELECT a.leg FROM legs a, legs b LIMIT 50000", "That's 50,000.")]
    public void AQueryLimit_OverTwentyOrMoreThanABareLiteral_AllowsNothing(string sql, string sentence)
    {
        var check = new NumberCheck();
        check.AllowInputs(new SqlQueryCall("id", sql));

        Assert.False(check.Passes(sentence));
    }

    [Fact]
    public void AQueryOfLimit150_CutsTheResult_AndAllowsNeitherTheBoundNorTheCount()
    {
        // 196 rows cut to 150 by the bound, which is over 20 and so no input.
        const string Sql = "SELECT a.leg FROM legs a, legs b LIMIT 150";
        var check = CheckOf(Run(Sql));
        check.AllowInputs(new SqlQueryCall("id", Sql));

        Assert.False(check.Passes("You made 150."));
    }

    [Fact]
    public void AQueryOfLimit50000_AllowsNot50000_AndTheCountItDidNotReachIsTheStores()
    {
        const string Sql = "SELECT a.leg FROM legs a, legs b LIMIT 50000";
        var check = CheckOf(Run(Sql));
        check.AllowInputs(new SqlQueryCall("id", Sql));

        Assert.False(check.Passes("You made 50,000."));
        Assert.True(check.Passes("That's 196 pairs."));
    }

    [Fact]
    public void AQueryOfAMonth_AllowsTheMonthWhole_ByItsNameToo_AndNotItsYear()
    {
        var check = new NumberCheck();
        check.AllowInputs(new SqlQueryCall("id", "SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE month = '2026-11' AND kind = 'ammunition'"));

        Assert.True(check.Passes("Last month, 2026-11, you spent nothing on ammunition."));
        Assert.True(check.Passes("Your books have one ammunition payment for November 2026."));
        Assert.True(check.Passes("In november, 2026."));
        Assert.False(check.Passes("In 2026."));
        Assert.False(check.Passes("In October 2026."));
        Assert.False(check.Passes("On the 3rd of November 2026."));
        Assert.False(check.Passes("In 2026-10."));
    }

    [Fact]
    public async Task Ask_AnAnswerSayingTheQuerysLimitAndMonth_IsSpoken()
    {
        _llm.Call(("query", """{"sql": "SELECT activity FROM runs WHERE month = '2026-11' ORDER BY run DESC LIMIT 3"}"""));
        _llm.Answer("Your last three runs in 2026-11.");

        var ending = await Answers(_store.Tool).AskAsync("what were my last three runs", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        Assert.Equal("Your last three runs in 2026-11.", Assert.IsType<TextSaying>(Assert.Single(_said)).Text);

        // The result's count, 3, equals the bound and is withheld: only the LIMIT, as an input, allows "three".
        var run = Run("SELECT activity FROM runs WHERE month = '2026-11' ORDER BY run DESC LIMIT 3");
        Assert.Equal(3, Rows(run).Count);
        Assert.DoesNotContain("3", run.Allowed);
        var check = new AnswerCheck(DateOnly.Parse(Today, CultureInfo.InvariantCulture));
        check.Ran(run);
        Assert.Empty(check.Failures(["Your last three runs in 2026-11."]));
    }

    [Fact]
    public void AnswerCheck_ARefusedQuery_AllowsNotEvenItsLimit()
    {
        var run = _store.Tool.Run("SELECT * FROM history.runs LIMIT 3");
        Assert.NotNull(run.Refused);
        var check = new AnswerCheck(DateOnly.Parse(Today, CultureInfo.InvariantCulture));

        check.Ran(run);

        var failure = Assert.Single(check.Failures(["Your last three runs."]));
        Assert.Equal(new CheckCut("three", FigureKind.Words, "Your last three runs."), failure);
    }

    private readonly FakeLlmClient _llm = new();
    private readonly List<object> _said = [];
    private readonly List<IReadOnlyList<FixedPhrase>> _carried = [];
    private readonly StringWriter _logText = new();

    private Answers Answers(IStoreQueries? store)
    {
        var keys = new FakeKeyStore { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        return new Answers(
            new LlmSender(_llm, keys, TimeProvider.System, log),
            new FakeGameReadings(),
            new ExchangeBudget(TimeProvider.System),
            saying => _said.Add(saying.Value!),
            (phrases, _) => _carried.Add(phrases),
            TimeProvider.System,
            log,
            store: store);
    }

    private ToolResultBlock SentResult(int request) =>
        _llm.Requests[request].Messages[^1].Content.Select(b => b.Value).OfType<ToolResultBlock>().First();

    [Fact]
    public async Task Ask_AQuery_IsOfferedBesideGameAction_AndItsAnswerFromTheResultIsSpoken()
    {
        _llm.Call(("query", """{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining'"}"""));
        _llm.Answer("Mining made 55,000.");

        var ending = await Answers(_store.Tool).AskAsync("what did mining make", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        Assert.Equal(LlmTools.All.Select(t => t.Name), _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.Contains(LlmTools.Query, _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.False(SentResult(1).IsError);
        Assert.Equal("Mining made 55,000.", Assert.IsType<TextSaying>(Assert.Single(_said)).Text);
        Assert.Contains("The tool query was called", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("SELECT", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_ARefusedQuery_IsAnErrorResult_AndTheAnswerAfterItIsSpokenUnchecked()
    {
        _llm.Call(("query", """{"sql": "SELECT * FROM history.runs"}"""));
        _llm.Answer("Mining made 55,000.");

        var ending = await Answers(_store.Tool).AskAsync("what did mining make", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        Assert.True(SentResult(1).IsError);
        Assert.Contains(QueryConnection.NotAllowed, SentResult(1).Text(), StringComparison.Ordinal);
        Assert.Equal("Mining made 55,000.", Assert.IsType<TextSaying>(Assert.Single(_said)).Text);
        Assert.Contains("The tool query was refused", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_AQuery_WithNoStore_IsAnsweredThatTheBooksCantBeRead()
    {
        _llm.Call(("query", """{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs"}"""));
        _llm.Answer("My books can't be read just now.");

        await Answers(null).AskAsync("what did I make", TestContext.Current.CancellationToken);

        Assert.True(SentResult(1).IsError);
        Assert.Contains(StoreQueryTool.NoStoreNote, SentResult(1).Text(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_AnActionBesideAQuery_IsNotCarriedOut_AndAFigureTheQueryWroteIsSpokenButFailsTheCheck()
    {
        var llm = _llm;
        var said = _said;
        var carried = _carried;
        var answers = Answers(_store.Tool);
        llm.Call(("query", """{"sql": "SELECT 50000 AS profit_auec"}"""), ("game_action", """{"action": "eject"}"""));
        llm.Answer("You made 50,000.");

        await answers.AskAsync("what did I make, and eject", TestContext.Current.CancellationToken);

        Assert.Empty(carried);
        Assert.Equal("command_on_its_own", Assert.IsType<ClipSaying>(said[0]).Clip);
        Assert.Equal("You made 50,000.", Assert.IsType<TextSaying>(said[^1]).Text);
        var result = llm.Requests[1].Messages[^1].Content.Select(b => b.Value).OfType<ToolResultBlock>().First();
        Assert.False(result.IsError);
        Assert.Contains("50,000", result.Text(), StringComparison.Ordinal);

        // measure-llm's check still tells the query's own number from one the store gave (docs/voice-llm-checking.md "Checking the Answer").
        var check = new AnswerCheck(DateOnly.Parse(Today, CultureInfo.InvariantCulture));
        check.Ran(Run("SELECT 50000 AS profit_auec"));
        Assert.Equal("50,000", Assert.Single(check.Failures(["You made 50,000."])).Failed);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
