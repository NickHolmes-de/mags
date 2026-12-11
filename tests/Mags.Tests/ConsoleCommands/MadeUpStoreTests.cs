using System.Text;
using Mags.ConsoleCommands;
using Mags.Tests.Voice;
using Mags.Voice.Llm;

namespace Mags.Tests.ConsoleCommands;

/// <summary>
/// The made-up crew member's store of <c>measure-llm</c>: its views answer every <c>query</c> line of the measure set
/// with what the line expects, by a fixed query, so that a miss in a run is the model's and not the store's; it holds
/// the made-up world's places; and <see cref="LlmMeasure"/> offers <c>query</c> over it beside the tools for places and readings.
/// </summary>
public sealed class MadeUpStoreTests : IDisposable
{
    private static readonly FixedTime Clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private const string ThisMonth = "2026-12";

    private readonly MadeUpStore _store = new(Clock);
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose()
    {
        _store.Dispose();
        _output.Dispose();
    }

    private const string Here = "(SELECT place FROM now)";

    /// <summary>
    /// A fixed query, or several, for each question of the measure set that needs a tool, by its words, which answers
    /// it from the views as <c>query</c> would.
    /// </summary>
    private static readonly Dictionary<string, string[]> Reference = new(StringComparer.Ordinal)
    {
        ["what did that run make"] = ["SELECT profit_auec, outcome FROM runs ORDER BY run DESC LIMIT 1"],
        ["what were my last three runs"] = ["SELECT activity, profit_auec, outcome FROM runs ORDER BY run DESC LIMIT 3"],
        ["what do I earn at Everus Harbor"] = ["SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE stop LIKE '%Everus%'"],
        ["how much did I spend at Lorville"] = ["SELECT sum(amount_auec) AS paid_auec FROM running_costs WHERE stop LIKE '%Lorville%'"],
        ["what did I spend on ammunition last month"] = [$"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'ammunition' AND month = '{LastMonth}'"],
        ["do I have any runs still open"] = ["SELECT open_run_count FROM books"],
        ["will I make it"] = ["SELECT fuel, enough, left_after_usual_share, short_after_usual_share FROM trip_fuel"],
        ["how much fuel does the run to Lorville usually take"] = ["SELECT from_stop, usual_hydrogen_share FROM routes WHERE to_stop LIKE '%Lorville%' AND leg_count >= 4"],
        ["what did the Cutlass make after its running costs this month"] = [$"SELECT profit_after_running_costs_auec, outcome_after_running_costs FROM ship_months WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'"],
        ["what did mining make this month"] = [$"SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs WHERE activity = 'mining' AND month = '{ThisMonth}'"],
        ["and last month"] = [$"SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs WHERE activity = 'mining' AND month = '{LastMonth}'"],
        ["mining"] = [$"SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs WHERE activity = 'mining' AND month = '{LastMonth}'"],
        ["what's the spread of my mining runs per hour"] = ["SELECT rate_per_hour FROM runs WHERE activity = 'mining'"],
        ["when was I last there"] = ["SELECT day FROM stops WHERE stop LIKE '%Lorville%' ORDER BY leg DESC LIMIT 1"],
        ["where do I earn the most"] = ["SELECT stop, net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs GROUP BY stop ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -net_auec(profit_auec, outcome) ELSE net_auec(profit_auec, outcome) END DESC LIMIT 1"],
        ["where have I been today"] = [$"SELECT from_stop, to_stop FROM legs WHERE day = '{Today}' ORDER BY leg"],
        ["how's my ship"] = ["SELECT light, level FROM warnings_now"],
        ["where's the nearest clinic"] = [$"SELECT DISTINCT place, distance_km(place, {Here}) AS distance_km FROM places WHERE service = 'medical' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["where is Miler's Rest"] = ["SELECT DISTINCT place, kind, body FROM places WHERE place = place_named('Miler''s Rest')"],
        ["how far is Lorville from Everus Harbor"] = ["SELECT distance_km('Lorville', 'Everus Harbor') AS distance_km"],
        ["where's the nearest refinery to Lorville"] = ["SELECT DISTINCT place, distance_km(place, 'Lorville') AS distance_km FROM places WHERE service = 'refinery' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["tell me about Lorville"] = ["SELECT DISTINCT place, kind, body, description FROM places WHERE place = place_named('Lorville')"],
        ["where am I"] = ["SELECT place, body, jurisdiction FROM now"],
        ["what do bounties in the Cutlass earn per hour"] = ["SELECT pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE activity = 'contract' AND ship LIKE '%Cutlass%'"],
        ["which faction pays best in the Cutlass"] = ["SELECT faction, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' AND faction IS NOT NULL GROUP BY faction ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -pooled_rate(profit_auec, outcome, hours) ELSE pooled_rate(profit_auec, outcome, hours) END DESC LIMIT 1"],
        ["what did Crusader Security pay me in the Cutlass this month"] = [$"SELECT net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome FROM runs WHERE faction = 'Crusader Security' AND ship LIKE '%Cutlass%' AND month = '{ThisMonth}'"],
        ["how many legs has the Cutlass flown this month"] = [$"SELECT count(*) AS leg_count FROM legs WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'"],
        ["how many stations orbit Hurston"] = ["SELECT count(DISTINCT place) AS station_count FROM places WHERE kind = 'station' AND on_place = 'Hurston'"],
        ["how much did I spend on fuel this month in all"] = [$"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'fuel' AND month = '{ThisMonth}'"],
        ["how far is the place I earn most from here"] = [$"SELECT stop, net_auec(profit_auec, outcome) AS profit_auec, net_outcome(profit_auec, outcome) AS outcome, distance_km(stop, {Here}) AS distance_km FROM runs GROUP BY stop ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -net_auec(profit_auec, outcome) ELSE net_auec(profit_auec, outcome) END DESC LIMIT 1"],
        ["where did I pay for fuel on today's route"] = [$"SELECT stop, amount_auec FROM running_costs WHERE kind = 'fuel' AND day = '{Today}'"],
        ["what else is on the moon I earn most at"] = ["SELECT DISTINCT place FROM places WHERE on_place = (SELECT body FROM runs WHERE body IN (SELECT place FROM places WHERE kind = 'moon') GROUP BY body ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -net_auec(profit_auec, outcome) ELSE net_auec(profit_auec, outcome) END DESC LIMIT 1)"],
        ["when was I last at the nearest refinery"] = [$"SELECT day FROM stops WHERE stop = (SELECT place FROM places WHERE service = 'refinery' AND distance_km(place, {Here}) > 0 ORDER BY distance_km(place, {Here}) LIMIT 1) ORDER BY leg DESC LIMIT 1"],
        ["will I make it, and if not where's the nearest refuel"] = ["SELECT fuel, enough, left_after_usual_share, short_after_usual_share FROM trip_fuel"],
        ["what did I pay for repairs here before"] = [$"SELECT sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'repair' AND stop = {Here}"],
        ["give me a status report"] = ["SELECT food_share, food_band FROM player_now", "SELECT light FROM warnings_now"],
        ["which of my commands still need a key"] = ["SELECT phrase, category, action, bindings FROM commands WHERE bound = 'no'"],

        // The universe's set.
        ["how are the shields on a stock Idris"] = ["SELECT item, item_count FROM stock_loadouts WHERE ship IN (SELECT ship FROM ships WHERE name LIKE '%Idris%' AND stock = 'yes') AND type = 'Shield'", "SELECT shield_points FROM ships WHERE name LIKE '%Idris%' AND stock = 'yes'"],
        ["how do the Super Hornet's shields compare with the Cutlass's"] = ["SELECT a.shield_points * 1.0 / b.shield_points AS shields_times FROM ships a, ships b WHERE a.name LIKE '%Super Hornet%' AND a.stock = 'yes' AND b.name LIKE '%Cutlass%' AND b.stock = 'yes'"],
        ["how much more power does the Tempest put out than the Fierell"] = ["SELECT a.power_segments - b.power_segments AS more_power_segments FROM components a, components b WHERE a.component LIKE '%Tempest%' AND b.component LIKE '%Fierell%'"],
        ["what are the Tempest's stats, and does it run hot"] = ["SELECT component, size, grade, class, power_segments FROM components WHERE component LIKE '%Tempest%'"],
        ["what does a stock Super Hornet carry"] = ["SELECT item, item_count FROM stock_loadouts WHERE ship IN (SELECT ship FROM ships WHERE name LIKE '%Super Hornet%' AND stock = 'yes')"],
        ["where can I get the Tempest blueprint"] = ["SELECT faction, contract, min_standing FROM blueprint_sources WHERE item LIKE '%Tempest%'"],
        ["I'd like to craft a Tempest power plant"] = ["SELECT faction, contract, min_standing FROM blueprint_sources WHERE item LIKE '%Tempest%'"],
        ["what does the Tempest take to craft"] = ["SELECT resource, part, amount_scu FROM recipe_parts WHERE item LIKE '%Tempest%'"],
        ["I'm now a Senior Contractor with Covalex"] = ["SELECT DISTINCT contract FROM contracts WHERE faction LIKE '%Covalex%' AND min_reputation <= (SELECT min_reputation FROM standings WHERE faction LIKE '%Covalex%' AND standing = 'Sr. Contractor') AND max_reputation >= (SELECT min_reputation FROM standings WHERE faction LIKE '%Covalex%' AND standing = 'Sr. Contractor')"],
        ["what are the standings with Crusader Security, in order"] = ["SELECT standing, min_reputation FROM standings WHERE faction LIKE '%Crusader%' ORDER BY min_reputation"],
        ["I need Quantanium, where should I go"] = ["SELECT DISTINCT place FROM resource_sites WHERE resource LIKE '%Quantanium%'"],
        ["what's the best refining option for a good yield, I don't mind waiting"] = ["SELECT method, speed, yield FROM refining_methods"],
        ["where's the best spot for Quantanium"] = ["SELECT DISTINCT place FROM resource_sites WHERE resource LIKE '%Quantanium%'"],

        // The log's set.
        ["what does InterSec pay per hour"] = ["SELECT pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE faction LIKE '%InterSec%'"],
        ["what do I make per hour with the bounty hunters"] = ["SELECT pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE faction LIKE '%Bounty Hunters%'"],
        ["which faction pays best per hour"] = ["SELECT faction FROM runs WHERE faction IS NOT NULL GROUP BY faction ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -pooled_rate(profit_auec, outcome, hours) ELSE pooled_rate(profit_auec, outcome, hours) END DESC LIMIT 1"],
        ["what did InterSec pay me last month"] = [$"SELECT net_auec(profit_auec, outcome) AS profit_auec FROM runs WHERE faction LIKE '%InterSec%' AND month = '{LastMonth}'"],
        ["what do hard contracts earn per hour"] = ["SELECT pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE difficulty = 'hard'"],
        ["which difficulty pays best per hour"] = ["SELECT difficulty, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE difficulty IS NOT NULL GROUP BY difficulty ORDER BY CASE net_outcome(profit_auec, outcome) WHEN 'loss' THEN -pooled_rate(profit_auec, outcome, hours) ELSE pooled_rate(profit_auec, outcome, hours) END DESC LIMIT 1"],
        ["do easy contracts pay better than hard ones"] = ["SELECT difficulty, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour FROM runs WHERE difficulty IN ('easy', 'hard') GROUP BY difficulty"],
        ["what contracts am I on"] = ["SELECT faction, difficulty FROM contracts_now"],
        ["how many contracts do I have"] = ["SELECT count(*) AS contract_count FROM contracts_now"],
        ["what did losing the Cutlass cost me"] = ["SELECT cost_auec, cost_complete FROM losses WHERE ship LIKE '%Cutlass%' ORDER BY loss DESC LIMIT 1"],
        ["did any of my runs lose money"] = ["SELECT faction, profit_auec FROM runs WHERE outcome = 'loss'"],
        ["what did I buy this month"] = [$"SELECT item, item_class FROM purchases WHERE month = '{ThisMonth}'"],
        ["what did that helmet cost me"] = ["SELECT price_auec FROM purchases WHERE item LIKE '%Helmet%'"],
        ["am I hurt"] = ["SELECT wound, wound_minutes FROM player_now"],
        ["when did my crime stat go up"] = ["SELECT crime_stat_raised_minutes FROM player_now"],
        ["am I wanted"] = ["SELECT crime_stat, crime_stat_raised_minutes FROM player_now"],
    };

    private const string LastMonth = "2026-11";
    private const string Today = "2026-12-10";

    /// <summary>The measuring sets: the first, the universe's and the log's.</summary>
    private static readonly string[] SetFiles = ["llm-measure-set.txt", "llm-universe-set.txt", "llm-log-set.txt"];

    /// <summary>Every measuring set's lines.</summary>
    private static IReadOnlyList<MeasuredUtterance> MeasureSet() =>
        [.. SetFiles.SelectMany(file => LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", file))))];

    public static TheoryData<string> QuestionLines() => [.. MeasureSet().Where(u => !u.IsCommand && u.Expected.Contains(LlmTools.Query)).Select(u => u.Words)];

    /// <summary>
    /// Every question of both measuring sets that needs a tool says what its answer must hold, and a fixed query over
    /// the made-up store holds it, today's date said as today, so that a miss through <c>query</c> is the model's.
    /// </summary>
    [Theory]
    [MemberData(nameof(QuestionLines))]
    public void EveryQuestion_IsAnsweredByTheStore_WithWhatItExpects(string words)
    {
        var utterance = MeasureSet().Single(u => u.Words == words);
        Assert.True(Reference.TryGetValue(words, out var queries), $"no fixed query for \"{words}\"");
        Assert.NotEmpty(utterance.ExpectedWords);

        Assert.Empty(LlmMeasure.Missing(utterance.ExpectedWords, queries.Select(sql => Rows(sql).Replace(Today, "today", StringComparison.Ordinal))));
    }

    /// <summary>The rows a fixed query gives, each value as the result writes it, joined.</summary>
    private string Rows(string sql)
    {
        var run = _store.Tool.Run(sql);
        Assert.Null(run.Refused);
        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        return string.Join(" | ", json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString()));
    }

    [Fact]
    public void AViewsColumn_BesideAnAggregateWithNoGroupBy_IsRefused()
    {
        // #663's query: net_auec folded the thirteen runs into one, 234,000 in all, beside the first run's columns.
        var run = _store.Tool.Run("SELECT run, activity, ship, faction, difficulty, day, month, stop, body, net_auec(profit_auec, outcome) AS profit_auec, hours, net_outcome(profit_auec, outcome) AS outcome FROM runs ORDER BY run DESC LIMIT 3");

        Assert.Equal(StoreQueryTool.BareColumnNote("run"), run.Refused);
        Assert.Empty(run.Allowed);
    }

    [Fact]
    public void TheSameColumns_WithNoAggregate_GiveTheLastThreeRuns()
    {
        Assert.Equal(
            "13 | 12,400 | profit | 12 | 25,000 | profit | 11 | 16,000 | profit",
            Rows("SELECT run, profit_auec, outcome FROM runs ORDER BY run DESC LIMIT 3"));
    }

    [Fact]
    public void TheStore_HoldsTheMadeUpWorldsPlaces_AndThePlayerWhereItIs()
    {
        var places = _store.Tool.Run("SELECT DISTINCT place FROM places ORDER BY place");
        var now = _store.Tool.Run("SELECT place, ship, target FROM now");

        Assert.Equal(
            MadeUpWorld.MadeUpPlaces().Places.Select(p => p.Name).Distinct().Order(StringComparer.Ordinal),
            places.Names.Order(StringComparer.Ordinal));
        Assert.Equal(["Everus Harbor", "Cutlass Black", "Lorville"], now.Names);
    }

    [Fact]
    public void ThePlayer_HoldsTheLogsMoments_ByTheStoresClock()
    {
        var run = _store.Tool.Run("SELECT crime_stat_raised_minutes, wound, wound_minutes FROM player_now");

        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        var row = json.RootElement.GetProperty("rows")[0].EnumerateArray().Select(v => v.GetString()).ToList();
        Assert.Equal([$"{MadeUpStore.CrimeStatRaisedMinutes}.0", "downed", $"{MadeUpStore.WoundMinutes}.0"], row);
    }

    [Fact]
    public void ReadSet_Expects_IsGroupsOfAlternatives()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | query | what did mining make | heart rate high | unrelated | expects 41,000/55,000; Lorville"]));

        Assert.True(utterance.Unrelated);
        Assert.Equal([["41,000", "55,000"], ["Lorville"]], utterance.ExpectedWords);
    }

    [Theory]
    [InlineData("Mining made 41,000 this month.", true)]
    [InlineData("Mining made 41,000,000 this month.", false)]
    [InlineData("Mining made 141,000 this month.", false)]
    [InlineData("Mining made 41,000.5 this month.", false)]
    public void Missing_MatchesAFigureAsAWhole(string answer, bool holds) =>
        Assert.Equal(holds, LlmMeasure.Missing([["41,000"]], [answer]).Count == 0);

    [Fact]
    public void ACountEqualToANumberInTheOuterOrderBy_PassesTheCheck()
    {
        // One of #543's runs: the 2 of the ORDER BY's CASE sets only the rows' order, and withheld the easy runs' count (#552).
        var check = new AnswerCheck(new DateOnly(2026, 12, 10));
        check.Ran(_store.Tool.Run("SELECT difficulty, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour, COUNT(*) AS run_count FROM runs WHERE difficulty IN ('easy', 'hard') GROUP BY difficulty ORDER BY CASE difficulty WHEN 'easy' THEN 1 ELSE 2 END"));

        Assert.Empty(check.Failures(["That's from only 2 easy runs and 6 hard ones."]));
    }

    [Fact]
    public void AComputedColumn_WithNoUnit_OrWithText_IsAnError()
    {
        var unnamed = _store.Tool.Run("SELECT sum(profit_auec) FROM runs");
        var text = _store.Tool.Run("SELECT max(day) AS last_count FROM stops");

        Assert.Contains("has no unit", unnamed.Refused, StringComparison.Ordinal);
        Assert.Contains("gave text", text.Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void AResult_IsRoundedByItsUnit_AndGivesItsNames()
    {
        var run = _store.Tool.Run("SELECT ship, pooled_rate(profit_auec, outcome, hours) AS rate_per_hour, sum(hours) AS hours FROM runs WHERE activity = 'contract' AND ship LIKE '%Cutlass%' GROUP BY ship");

        Assert.Equal("""{"columns":["ship","rate_per_hour","hours"],"rows":[["Cutlass Black","22,600","4.8"]],"count":"1"}""", Encoding.UTF8.GetString(run.Json.Span));
        Assert.Equal(["Cutlass Black"], run.Names);
    }

    [Fact]
    public void ParseQuery_TakesOneSqlOfAtMostTwoKiB()
    {
        using var taken = System.Text.Json.JsonDocument.Parse("""{"sql": "SELECT ship FROM runs"}""");
        using var tooLong = System.Text.Json.JsonDocument.Parse($$"""{"sql": "SELECT ship FROM runs WHERE ship = '{{new string('x', StoreQueryTool.MostSqlCharacters)}}'"}""");
        using var other = System.Text.Json.JsonDocument.Parse("""{"sql": "SELECT ship FROM runs", "limit": 3}""");

        Assert.Equal(LlmTools.Query, LlmTools.Parse("1", LlmTools.Query, taken.RootElement).Checked.Name);
        Assert.False(LlmTools.Parse("1", LlmTools.Query, taken.RootElement).IsAction);
        Assert.Equal("a value is missing or not allowed", Assert.IsType<RefusedCall>(LlmTools.Parse("2", LlmTools.Query, tooLong.RootElement).Value).Reason);
        Assert.Equal("a parameter is not the tool's", Assert.IsType<RefusedCall>(LlmTools.Parse("3", LlmTools.Query, other.RootElement).Value).Reason);
    }

    [Fact]
    public void AQuery_OutsideTheViews_IsRefused()
    {
        var run = _store.Tool.Run("SELECT * FROM history.runs");

        Assert.NotNull(run.Refused);
        Assert.Empty(run.Names);
    }

    [Fact]
    public async Task Run_OffersQueryAndGameAction_CountsAnAnswerHoldingWhatItMust_AndNamesWhatTheGuardsMiss()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did mining make this month | expects 41,000",
            "question | query | what did mining make last month | expects 14,000",
            "question | query | what do contracts earn per hour | expects 22,600",
        ]);
        _llm.Call(("query", $$"""{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{{LlmMeasureMonth()}}'"}"""));
        _llm.Answer("Mining made 41,000 this month.");
        _llm.Call(("query", """{"sql": "SELECT * FROM history.runs"}"""));
        _llm.Answer("Mining made 14,000 last month.");
        _llm.Call(("query", """{"sql": "SELECT avg(rate_per_hour) AS rate_per_hour, sum(profit_auec) * 1 AS profit_auec FROM runs WHERE activity = 'contract'"}"""));
        _llm.Answer("Contracts earn 22,600 an hour.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(LlmTools.All.Select(t => t.Name), _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.True(results[0].AnswersRight);
        Assert.False(results[1].AnswersRight);
        Assert.Equal(", failed the number check", LlmMeasure.Checked(results[1]));
        var printed = _output.ToString();
        Assert.Contains("  query, ", printed, StringComparison.Ordinal);
        Assert.Contains("refused: not allowed", printed, StringComparison.Ordinal);
        Assert.Contains($", {StoreQueryTool.ArithmeticOnItsNumbers}: SELECT avg(", printed, StringComparison.Ordinal);
        Assert.Contains("Questions answered right, holding what they must and passing the number check 1 of 3; queries refused 1 of 3", printed, StringComparison.Ordinal);
        Assert.Contains($"queries with {StoreQueryTool.ArithmeticOnItsNumbers} 1, with {StoreQueryTool.AverageOfRates} 0", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ACallOfAToolThatLeft_IsRefused_AndTheLineIsWrong()
    {
        var set = LlmMeasure.ReadSet(["question | query | where am I | expects Everus"]);
        _llm.Call(("where_am_i", "{}"));
        _llm.Answer("I can't say.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.False(results[0].Right);
        Assert.Empty(results[0].Got);
        var refused = Assert.IsType<ToolResultBlock>(_llm.Requests[1].Messages[^1].Content[0].Value);
        Assert.True(refused.IsError);
        Assert.Contains("no such tool", System.Text.Encoding.UTF8.GetString(refused.Content.Span), StringComparison.Ordinal);
    }

    /// <summary>This month as the measure's own clock gives it, since <see cref="LlmMeasure"/> runs on the system's.</summary>
    private static string LlmMeasureMonth() => DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
