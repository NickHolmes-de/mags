using Mags.ConsoleCommands;
using Mags.Tests.Voice;
using Mags.Voice.Llm;

namespace Mags.Tests.ConsoleCommands;

/// <summary>
/// <c>query</c> as the only tool that reads (docs/voice-llm-views.md "The Store's Query"): its description names every view's column and every function;
/// the made-up store's views and functions answer the places and the readings as the measure set expects; and
/// <c>measure-llm</c> offers the app's tools: <c>query</c>, <c>ship_build</c> and <c>game_action</c>.
/// </summary>
public sealed class QueryAloneTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Today = "2026-12-10";

    private readonly MadeUpStore _store = new(new FixedTime(Noon));
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose()
    {
        _store.Dispose();
        _output.Dispose();
    }

    [Fact]
    public void TheReadings_CanBreathe_AndTheTanksShare_AreInTheViews()
    {
        Assert.Equal("no", Rows("SELECT breathable FROM player_now"));
        Assert.Equal("40%", Rows("SELECT hydrogen_share FROM ship_now"));
    }

    [Fact]
    public void PlaceNamed_MatchesAMisspeltName_AndNothingForNoPlace()
    {
        Assert.Equal("Miller's Rest", Rows("SELECT DISTINCT place FROM places WHERE place = place_named('Miler''s Rest')"));
        Assert.Equal(string.Empty, Rows("SELECT DISTINCT place FROM places WHERE place = place_named('Nowhere At All')"));
    }

    [Fact]
    public void DistanceKm_IsInAStraightLine_AndNoneAcrossSystemsOrForNoPlace()
    {
        Assert.Equal("400,000 km", Rows("SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km"));
        Assert.Equal(string.Empty, Rows("SELECT distance_km('Lorville', 'Nowhere At All') AS distance_km"));
    }

    [Fact]
    public void TheAppsPlaceNamed_LeavesAsAName_AndTextAroundItIsRefused()
    {
        Assert.Equal("Miller's Rest", Rows("SELECT place_named('Miler''s Rest') AS place"));
        Assert.Contains("gave text", _store.Tool.Run("SELECT 'at ' || place_named('Lorville') AS place_count").Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void NetOutcome_LeavesAsTheGroupsWord_BesideAPlaceNamed_AndAnyOtherUseIsRefused()
    {
        Assert.Equal("profit overall", Rows("SELECT net_outcome(profit_auec, outcome) AS outcome FROM runs"));
        Assert.Equal("Miller's Rest | profit overall", Rows("SELECT place_named('Miler''s Rest') AS place, net_outcome(profit_auec, outcome) AS outcome FROM runs"));
        Assert.NotNull(_store.Tool.Run("SELECT upper(net_outcome(profit_auec, outcome)) AS outcome FROM runs").Refused);
        Assert.NotNull(_store.Tool.Run("SELECT * FROM (SELECT net_outcome(profit_auec, outcome) AS outcome FROM runs)").Refused);
    }

    [Fact]
    public void NetOutcome_OverAGroupWithALoss_SaysTheNetOverall_WhileEachRowKeepsItsWord()
    {
        // The Guild's two runs: one lost money, and the group came out in profit (#551).
        Assert.Equal("profit overall", Rows("SELECT net_outcome(profit_auec, outcome) AS outcome FROM runs WHERE faction = 'Bounty Hunters Guild'"));
        Assert.Equal("loss | profit", Rows("SELECT outcome FROM runs WHERE faction = 'Bounty Hunters Guild' ORDER BY outcome"));
    }

    [Fact]
    public void NetOutcome_ItsWordAsAResultReadsIt_IsRefusedInAQuery()
    {
        var refused = _store.Tool.Run("SELECT faction FROM runs GROUP BY faction ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss overall' THEN 0 ELSE 1 END").Refused;
        Assert.Contains("write 'loss'", refused, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMeasures_KeepTheLedgersLeastCounts()
    {
        // Lorville to Everus Harbor has three legs: no spread, so each leg is read from legs.
        Assert.Equal("Everus Harbor | 3 | ", Rows("SELECT to_stop, leg_count, usual_hydrogen_share FROM routes WHERE from_stop = 'Lorville' AND to_stop = 'Everus Harbor'"));
        Assert.Equal("12% | 11% | 12%", Rows("SELECT usual_hydrogen_share, low_hydrogen_share, high_hydrogen_share FROM routes WHERE from_stop = 'Everus Harbor' AND to_stop = 'Lorville'"));
        Assert.Equal("hydrogen | 5 | 12% | 14% | 40% | 28% | 26% | ", Rows("SELECT fuel, leg_count, usual_share, most_share, in_tank_share, left_after_usual_share, left_after_most_share, reason FROM trip_fuel"));
    }

    [Fact]
    public void TripFuel_EachColumnKeepsItsKind()
    {
        // Each column read through the view names its table's column, so that a word is cleaned as a word and a share rounded as one.
        using var json = System.Text.Json.JsonDocument.Parse(_store.Tool.Run("SELECT * FROM trip_fuel").Json);
        Assert.Equal(
            ["ship", "from_stop", "to_stop", "fuel", "reason", "enough", "leg_count", "usual_share", "most_share", "in_tank_share", "left_after_usual_share", "left_after_most_share", "short_after_usual_share", "short_after_most_share"],
            json.RootElement.GetProperty("columns").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal("Cutlass Black | Everus Harbor | Lorville | hydrogen |  | yes | 5 | 12% | 14% | 40% | 28% | 26% |  | ", Rows("SELECT * FROM trip_fuel"));
    }

    [Fact]
    public void TheReadings_AreBandedAsTheStateNoteBandsThem()
    {
        Assert.Equal("18% | low | no | ", Rows("SELECT food_share, food_band, breathable, crime_stat FROM player_now"));
        Assert.Equal("Cutlass Black | 23 minutes | unknown | 2", Rows("SELECT ship, hydrogen_lasts, shields_band, warning_count FROM ship_now"));
    }

    [Fact]
    public async Task Run_OffersTheAppsTools_AndMeetsEachNeedByItsTool()
    {
        var set = LlmMeasure.ReadSet(["question | query | how am I doing | expects food", "command | lights_on | turn the lights on", "question | ship_build | how can I improve my ship"]);
        _llm.Call(("query", """{"sql": "SELECT food_share, food_band FROM player_now"}"""));
        _llm.Answer("Your food reads 18%, low.");
        _llm.Call(("game_action", """{"action": "lights_on"}"""));
        _llm.Call((LlmTools.ShipBuild, "{}"));
        _llm.Answer("Weighing a whole build is past my books for now.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(LlmTools.All, _llm.Requests[0].Tools);
        Assert.True(results[0].AnswersRight);
        Assert.Equal([LlmTools.Query], results[0].Got);
        Assert.True(results[1].Right);
        Assert.True(results[2].Right);
        Assert.Equal([LlmTools.ShipBuild], results[2].Got);
    }

    [Fact]
    public async Task Run_ShipBuildBesideAQuery_OrRefused_IsWrong()
    {
        var set = LlmMeasure.ReadSet(["question | ship_build | my Super Hornet is underpowered", "question | ship_build | how can I improve my ship"]);
        _llm.Call((LlmTools.ShipBuild, "{}"), ("query", """{"sql": "SELECT component FROM components"}"""));
        _llm.Answer("The Tempest would do it.");
        _llm.Call((LlmTools.ShipBuild, """{"ship": "Cutlass"}"""));
        _llm.Answer("Weighing a whole build is past my books for now.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.False(results[0].Right);
        Assert.Equal([LlmTools.Query, LlmTools.ShipBuild], results[0].Got);
        Assert.False(results[1].Right);
        Assert.Empty(results[1].Got);
    }

    [Fact]
    public void TheDescription_IsCounted()
    {
        // The description is on the cached prefix (docs/voice-llm-views.md "The Store's Query"), so a view adds as few words as do it.
        Assert.InRange(LlmTools.QueryTool.Description.Length, 4_000, 13_000);
    }

    /// <summary>
    /// The description names every view with each of its columns, and every function the queries may call but SQLite's
    /// plain ones.
    /// </summary>
    [Fact]
    public void TheDescription_NamesEveryViewAndColumn_AndTheFunctions()
    {
        var description = LlmTools.QueryTool.Description;
        foreach (var view in QueryViews.Names)
        {
            var run = _store.Tool.Run($"SELECT * FROM {view} LIMIT 1");
            Assert.Null(run.Refused);
            using var json = System.Text.Json.JsonDocument.Parse(run.Json);
            var columns = json.RootElement.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!);
            var listed = System.Text.RegularExpressions.Regex.Match(description, $@"\b{view}\(([^)]*)\)").Groups[1].Value;
            Assert.All(columns, c => Assert.Contains(c, listed.Split(", "), StringComparer.Ordinal));
        }

        Assert.All(["place_named(", "distance_km(", "pooled_rate(", "net_auec(", "net_outcome(", "median(", "percentile_cont("], f => Assert.Contains(f, description, StringComparison.Ordinal));
    }

    [Fact]
    public void AFunctionsEmptyText_IsEmptyText_NotNull()
    {
        using var connection = Mags.Store.Queries.QueryConnection.Open(
            ":memory:", [], [], [], [], [], [new("blank", 0, _ => string.Empty), new("odd", 0, _ => 1.5m)]);

        Assert.Equal(1L, connection.Run("SELECT blank() = '' AS same_count", 1).Rows[0][0]);
        Assert.Throws<Mags.Store.Queries.QueryRefusedException>(() => connection.Run("SELECT odd() AS odd_count", 1));
    }

    /// <summary>The rows a fixed query gives, each value as the result writes it, an empty value for a null, joined.</summary>
    private string Rows(string sql)
    {
        var run = _store.Tool.Run(sql);
        Assert.Null(run.Refused);
        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        return string.Join(" | ", json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString() ?? string.Empty))
            .Replace(Today, "today", StringComparison.Ordinal);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
