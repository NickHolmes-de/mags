using System.Text.Json;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;

namespace Mags.Tests.Voice;

public sealed class LlmToolsTests
{
    /// <summary>The case <see cref="LlmTools.Parse"/> gives, unwrapped from the union: the query, the action, or the refusal.</summary>
    internal static object Parse(string id, string name, JsonElement input) => LlmTools.Parse(id, name, input).Value!;

    [Fact]
    public void All_IsQueryShipBuildKeepNoteAndGameActionAlone()
    {
        Assert.Equal([LlmTools.Query, LlmTools.ShipBuild, LlmTools.KeepNote, LlmTools.GameAction], LlmTools.All.Select(t => t.Name));
        Assert.Same(LlmTools.QueryTool, LlmTools.All[0]);
        Assert.Same(LlmTools.ShipBuildTool, LlmTools.All[1]);
        Assert.Same(LlmTools.KeepNoteTool, LlmTools.All[2]);
        Assert.Same(LlmTools.GameActionTool, LlmTools.All[3]);
    }

    [Fact]
    public void KeepNote_TakesANoteAndALetter_AndIsNeverCalledWithAQueryOrAnAction()
    {
        var schema = Json(LlmTools.KeepNoteTool.InputSchema);
        var description = LlmTools.KeepNoteTool.Description;

        Assert.Equal(["note", "replaces"], schema.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal(NoteRules.Longest, schema.GetProperty("properties").GetProperty("note").GetProperty("maxLength").GetInt32());
        Assert.Equal(NoteRules.Letters, schema.GetProperty("properties").GetProperty("replaces").GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("never their words, with no number, never another player's name and never the player's own handle", description, StringComparison.Ordinal);
        Assert.Contains("never in one where you have queried, and never with game_action", description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"note": "Hates hauling."}""", "Hates hauling.", null)]
    [InlineData("""{"note": "  Hates hauling.\u0007 ", "replaces": "c"}""", "Hates hauling.", 2)]
    [InlineData("""{"note": "Swears \"never again\" at Yela.", "replaces": "j"}""", "Swears \"never again\" at Yela.", 9)]
    public void Parse_AKeptNote_IsCleaned_AndItsLetterCountedFromNought(string input, string note, int? replaces)
    {
        var call = Assert.IsType<KeepNoteCall>(Parse("toolu_1", LlmTools.KeepNote, Json(input)));

        Assert.Equal((note, replaces), (call.Note, call.Replaces));
    }

    [Theory]
    [InlineData("""{"note": "Lost 3 ships at Yela."}""", "a note holds no number")]
    [InlineData("""{"note": "Lost ٣ ships."}""", "a note holds no number")]
    [InlineData("""{"note": "Lost ½ a hull."}""", "a note holds no number")]
    [InlineData("""{"note": "  "}""", "the note is empty")]
    [InlineData("""{"note": 4}""", "the note is empty")]
    [InlineData("""{}""", "the note is empty")]
    [InlineData("""{"note": "Hates hauling.", "replaces": "k"}""", "replaces is not a note's letter")]
    [InlineData("""{"note": "Hates hauling.", "replaces": 1}""", "replaces is not a note's letter")]
    [InlineData("""{"note": "Hates hauling.", "why": "said so"}""", "a parameter is not the tool's")]
    public void Parse_ANoteTheRulesRefuse_IsRefusedWithItsReason(string input, string reason) =>
        Assert.StartsWith(reason, Assert.IsType<RefusedCall>(Parse("toolu_1", LlmTools.KeepNote, Json(input))).Reason, StringComparison.Ordinal);

    [Fact]
    public void Parse_ANoteUpToItsBound_IsTaken_AndOneLongerRefused()
    {
        var longest = new string('x', NoteRules.Longest);

        Assert.Equal(longest, Assert.IsType<KeepNoteCall>(Parse("toolu_1", LlmTools.KeepNote, Json(JsonSerializer.Serialize(new Dictionary<string, string> { ["note"] = longest })))).Note);
        Assert.Equal(
            "the note is longer than 200 characters",
            Assert.IsType<RefusedCall>(Parse("toolu_1", LlmTools.KeepNote, Json(JsonSerializer.Serialize(new Dictionary<string, string> { ["note"] = longest + "y" })))).Reason);
    }

    [Fact]
    public void NoteResult_HoldsNoDigit()
    {
        foreach (var outcome in Enum.GetValues<NoteOutcome>())
        {
            Assert.DoesNotMatch("[0-9]", LlmTools.NoteResult(outcome));
        }
    }

    [Fact]
    public void ShipBuild_TakesNoInput_AndIsCalledForABetterPartAlone_NeverForAComparison()
    {
        var description = LlmTools.ShipBuildTool.Description;

        Assert.Empty(Json(LlmTools.ShipBuildTool.InputSchema).GetProperty("properties").EnumerateObject());
        Assert.Contains("Call when the player asks how to improve a ship, or for a part better than one it has", description, StringComparison.Ordinal);
        Assert.Contains("Call it on its own, with no query.", description, StringComparison.Ordinal);
        Assert.Contains("How two parts the player names compare is query's.", description, StringComparison.Ordinal);
        Assert.DoesNotContain("game", description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ShipBuildNote_DeclinesWithNoPartAndNoFigure()
    {
        Assert.Contains("your books can't weigh one yet", LlmTools.ShipBuildNote, StringComparison.Ordinal);
        Assert.Contains("they name no better part and no figure for it", LlmTools.ShipBuildNote, StringComparison.Ordinal);
        Assert.DoesNotMatch("[0-9]", LlmTools.ShipBuildNote);
    }

    [Fact]
    public void ShipBuildNote_NamesTheCaseListsRuleCovers()
    {
        const string Case = "you can't help";
        Assert.Contains("When " + Case + ", say so in one short line", Answers.ListsRule, StringComparison.Ordinal);
        Assert.Contains("this is one " + Case + " with", LlmTools.ShipBuildNote, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("delete_ledger", "{}")]
    [InlineData("earnings", """{"period": "this_month", "by": "activity"}""")]
    [InlineData("where_is", """{"place": "Lorville"}""")]
    [InlineData("nearest", """{"services": ["vehicle_services"]}""")]
    [InlineData("distance", """{"to": "Shepherd's Rest"}""")]
    [InlineData("places_at", """{"body": "Hurston"}""")]
    [InlineData("where_am_i", "{}")]
    [InlineData("hydrogen_at_this_burn", "{}")]
    [InlineData("player_status", "{}")]
    [InlineData("ship_status", "{}")]
    public void Parse_AToolThatLeftOrNeverWas_IsRefusedAsNoSuchTool(string name, string input) =>
        Assert.Equal("no such tool", Assert.IsType<RefusedCall>(Parse("toolu_1", name, Json(input))).Reason);

    [Theory]
    [InlineData(LlmTools.Query, "{}")]
    [InlineData(LlmTools.Query, """{"sql": ""}""")]
    [InlineData(LlmTools.Query, """{"sql": 4}""")]
    [InlineData(LlmTools.Query, """{"sql": "SELECT ship FROM runs", "limit": 3}""")]
    [InlineData(LlmTools.GameAction, """{"action": "fire_all_weapons"}""")]
    [InlineData(LlmTools.GameAction, """{"action": "eject", "now": true}""")]
    [InlineData(LlmTools.ShipBuild, """{"ship": "Super Hornet"}""")]
    [InlineData(LlmTools.ShipBuild, "[]")]
    public void Parse_AnInputTheSchemaRefuses_RunsNothing(string name, string input) =>
        Assert.IsType<RefusedCall>(Parse("toolu_1", name, Json(input)));

    [Fact]
    public void Parse_AQuerysSql_IsTakenUpToItsBound()
    {
        var sql = "SELECT ship FROM runs WHERE ship = '" + new string('x', StoreQueryTool.MostSqlCharacters - 37) + "'";
        Assert.Equal(StoreQueryTool.MostSqlCharacters, sql.Length);

        Assert.Equal(sql, Assert.IsType<SqlQueryCall>(Parse("toolu_1", LlmTools.Query, Json(JsonSerializer.Serialize(new Dictionary<string, string> { ["sql"] = sql })))).Sql);
        Assert.IsType<RefusedCall>(Parse("toolu_1", LlmTools.Query, Json(JsonSerializer.Serialize(new Dictionary<string, string> { ["sql"] = sql + " " }))));
    }

    /// <summary>
    /// Each tool the request lists parses to a case of its own, never another tool's nor a refusal, so that a tool added
    /// to <see cref="LlmTools.All"/> without its case is caught (#246).
    /// </summary>
    [Fact]
    public void Parse_EachToolOfAll_GivesItsOwnCase()
    {
        var inputs = new Dictionary<string, (string Input, Type Case)>
        {
            [LlmTools.GameAction] = ($$"""{"action": "{{Mags.Voice.Phrases.PhraseTable.Commands[0].Name}}"}""", typeof(GameActionCall)),
            [LlmTools.Query] = ("""{"sql": "SELECT ship FROM runs"}""", typeof(SqlQueryCall)),
            [LlmTools.ShipBuild] = ("{}", typeof(ShipBuildCall)),
            [LlmTools.KeepNote] = ("""{"note": "Hates hauling."}""", typeof(KeepNoteCall)),
        };

        Assert.Equal(LlmTools.All.Select(t => t.Name).Order(StringComparer.Ordinal), inputs.Keys.Order(StringComparer.Ordinal));
        Assert.All(LlmTools.All, tool =>
        {
            var call = LlmTools.Parse("toolu_1", tool.Name, Json(inputs[tool.Name].Input));
            Assert.IsType(inputs[tool.Name].Case, call.Value);
            Assert.Equal(tool.Name, call.Checked.Name);
        });
    }

    [Fact]
    public void Parse_AToolNoQueryHas_IsRefused() =>
        Assert.IsType<RefusedCall>(Parse("toolu_1", "drop_tables", Json("{}")));

    [Fact]
    public void Services_AreTheStoresServices() =>
        Assert.Equal(Mags.Places.Services.All, LlmTools.Services);

    [Fact]
    public void Activities_AreTheLedgersActivities() =>
        Assert.Equal(Mags.Ledger.Activities.All, LlmTools.Activities);

    [Fact]
    public void EachToolsSchema_IsJson()
    {
        foreach (var tool in LlmTools.All)
        {
            using var schema = JsonDocument.Parse(tool.InputSchema);
            Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
        }
    }

    [Theory]
    [InlineData(12_437, "12,400")]
    [InlineData(845, "845")]
    [InlineData(20_666.6, "20,700")]
    [InlineData(-1_234, "-1,230")]
    [InlineData(0, "0")]
    [InlineData(7.4, "7")]
    [InlineData(1_995_000, "2,000,000")]
    public void Aeuc_RoundsToThreeSignificantFigures(double amount, string spoken) =>
        Assert.Equal(spoken, Figures.Aeuc(amount));

    [Theory]
    [InlineData(780_000, "780 km")]
    [InlineData(1_234_000, "1,200 km")]
    [InlineData(15_678_000, "16,000 km")]
    [InlineData(99_600, "100 km")]
    [InlineData(350, "0.35 km")]
    [InlineData(1.2e9, "1.2 million km")]
    [InlineData(2.46e10, "25 million km")]
    [InlineData(0, "0 km")]
    public void Kilometres_ADistance_IsTwoSignificantFigures(double metres, string spoken) =>
        Assert.Equal(spoken, Figures.Kilometres(metres));

    [Theory]
    [InlineData(180, "180")]
    [InlineData(15.6, "15.6")]
    [InlineData(58.799999237, "58.8")]
    [InlineData(0.04, "0.04")]
    [InlineData(0.005, "0.01")]
    [InlineData(1.005, "1.01")]
    [InlineData(2.675, "2.68")]
    [InlineData(1.10, "1.1")]
    [InlineData(-0.001, "0")]
    public void Scu_IsAtMostTwoDecimalPlacesWithoutTrailingZeros(double scu, string spoken) =>
        Assert.Equal(spoken, Figures.Scu(scu));

    [Theory]
    [InlineData(42240, "42,200")]
    [InlineData(2006, "2,010")]
    [InlineData(35.2, "35")]
    [InlineData(0, "0")]
    public void Points_IsThreeSignificantFigures(double points, string spoken) =>
        Assert.Equal(spoken, Figures.Points(points));

    [Theory]
    [InlineData(238314.3, "238,000")]
    [InlineData(629281.3, "629,000")]
    public void KilometresPerSecond_IsThreeSignificantFigures(double speed, string spoken) =>
        Assert.Equal(spoken, Figures.KilometresPerSecond(speed));

    [Theory]
    [InlineData(6.9, "6.9")]
    [InlineData(6.33, "6.3")]
    [InlineData(14, "14.0")]
    public void Seconds_IsOneDecimalPlace(double seconds, string spoken) =>
        Assert.Equal(spoken, Figures.Seconds(seconds));

    [Theory]
    [InlineData(8, "8.0")]
    [InlineData(1 + (10 / 60.0), "1.2")]
    [InlineData(151, "151.0")]
    public void Minutes_IsOneDecimalPlace(double minutes, string spoken) =>
        Assert.Equal(spoken, Figures.Minutes(minutes));

    [Theory]
    [InlineData(2, "2.0")]
    [InlineData(2.06, "2.1")]
    [InlineData(0.333, "0.3")]
    public void Times_IsOneDecimalPlace(double ratio, string spoken) =>
        Assert.Equal(spoken, Figures.Times(ratio));

    [Fact]
    public void HoursAndShares_AreRoundedAsSpoken()
    {
        Assert.Equal("0.6", Figures.Hours(0.6333));
        Assert.Equal("2.0", Figures.Hours(1.96));
        Assert.Equal("12%", Figures.Share(0.1249));
        Assert.Equal("-12%", Figures.Share(-0.12));
        Assert.Equal("0%", Figures.Share(-0.004));
        Assert.Equal("0.0", Figures.Hours(-0.04));
    }

    [Fact]
    public void EveryTool_SaysWhenToCallIt_AndEveryParameterHasADescription()
    {
        foreach (var tool in LlmTools.All)
        {
            Assert.StartsWith("Call ", tool.Description, StringComparison.Ordinal);
            foreach (var parameter in Json(tool.InputSchema).GetProperty("properties").EnumerateObject())
            {
                Assert.True(parameter.Value.TryGetProperty("description", out var described) && described.GetString()!.Length > 0, $"{tool.Name}.{parameter.Name} has no description");
            }
        }
    }

    [Fact]
    public void GameAction_NamesTheActionsThatAreMisread()
    {
        var description = LlmTools.GameActionTool.Description;

        Assert.EndsWith("Chaff is noise: deploy_noise. Decoys are flares: launch_decoys. all_countermeasures fires decoys and noise together, only when the player asks for all countermeasures; flares and chaff asked for together are launch_decoys and deploy_noise. Gear in or up is retract_landing_gear. Asking the tower for a pad is request_landing. Blowing the ship up is self_destruct.", description, StringComparison.Ordinal);
        string[] actions = ["deploy_noise", "launch_decoys", "all_countermeasures", "retract_landing_gear", "request_landing", "self_destruct"];
        Assert.All(actions, action => Assert.Contains(PhraseTable.Commands, command => command.Name == action));
    }

    [Fact]
    public void TheSystemPrompt_HoldsNoRoutingOfAQuery() =>
        Assert.DoesNotContain("call " + LlmTools.Query, Answers.SystemPrompt, StringComparison.Ordinal);

    [Fact]
    public void TheQuerysDescription_GivesThePlacesAndTheReadings_AsViewsAndFunctions()
    {
        var description = LlmTools.QueryTool.Description;

        foreach (var named in new[] { "places(", "now(", "player_now(", "ship_now(", "warnings_now(", "place_named(", "distance_km(", "hydrogen_lasts" })
        {
            Assert.Contains(named, description, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheQuerysDescription_SaysTheChartsMayBeOutOfDate_WithoutAPatch() =>
        Assert.Contains("When charts_dated is yes and the answer is about a place, add, in the world, that your charts may be out of date, never naming a patch or a build.", LlmTools.QueryTool.Description, StringComparison.Ordinal);

    [Fact]
    public void TheQuerysDescription_GroupsWhereThePlayerEarns_ByStopOrBody() =>
        Assert.Contains("stop and body are where its work ended, so a question of where the player earns is grouped by stop, or by body for a planet or moon, never by activity alone;", LlmTools.QueryTool.Description, StringComparison.Ordinal);

    [Fact]
    public void TheQuerysDescription_NeverSaysTheGame()
    {
        Assert.DoesNotContain("game", LlmTools.QueryTool.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheQuerysDescription_FiltersAStandingOnItsShortForm_AndReadsAPromotionAsWhatItOpens()
    {
        var description = LlmTools.QueryTool.Description;

        Assert.Contains("filter a standing on its short form as the rows hold it, such as faction LIKE '%Covalex%' AND standing = 'Sr. Contractor' for Senior Contractor, and say it in full only in the answer", description, StringComparison.Ordinal);
        Assert.Contains("a standing the player says they reached asks which contracts it opens", description, StringComparison.Ordinal);
    }

    private static JsonElement Json(string text) => JsonElement.Parse(text);
}
