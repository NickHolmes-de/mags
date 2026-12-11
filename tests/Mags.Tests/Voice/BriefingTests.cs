using Mags.App;
using Mags.ConsoleCommands;
using Mags.Places;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// The briefing of the moment (docs/voice-llm-briefing.md "The Briefing"): its lines from the store, then the state
/// note and the situation, each only when known, with no figure; and what <see cref="StoreQueryTool.ReadBriefing"/>
/// takes from the store's views and leaves out.
/// </summary>
public sealed class BriefingTests
{
    private static readonly BriefingFacts Everything = new(
        GameName.Of("Everus Harbor"),
        GameName.Of("Hurston"),
        GameName.Of("Stanton"),
        "A station in orbit of Hurston.",
        GameName.Of("Cutlass Black"),
        ChartsDated: true,
        "A light freighter.");

    [Fact]
    public void Briefing_WithEverything_HoldsWhereTheEntryTheChartsAndTheShipWithItsEntry_ThenTheNoteAndTheSituation()
    {
        var briefing = LlmAllowList.Briefing(Everything, new StateNow([new(StateNoteField.HeartRate, StateNoteBand.High)], Situation.InFlight));

        Assert.Equal(
            "At \"Everus Harbor\", on \"Hurston\", in \"Stanton\". Its entry on the charts: \"A station in orbit of Hurston.\" " +
            "The charts may be out of date. Aboard \"Cutlass Black\". Its maker's entry: \"A light freighter.\" " +
            "Not well now: heart rate high. Now: in flight.",
            briefing);
    }

    [Fact]
    public void Briefing_WithNotes_PutsThemAfterTheSession_AndBeforeTheNote()
    {
        var session = new SessionEvents(null, null, null, Died: true);

        var briefing = LlmAllowList.Briefing(BriefingFacts.None, new StateNow([new(StateNoteField.HeartRate, StateNoteBand.High)], Situation.InFlight, session), ["Hates hauling."]);

        Assert.Equal("The player died this session. Your notes on the player: (a) \"Hates hauling.\". Not well now: heart rate high. Now: in flight.", briefing);
    }

    [Fact]
    public void NotesLine_None_IsNull() => Assert.Null(NotesTable.Line([]));

    [Fact]
    public void NotesLine_AQuoteInANote_CannotCloseItsQuotes() =>
        Assert.Equal("Your notes on the player: (a) \"Calls it the 'Biscuit'.\".", NotesTable.Line(["Calls it the \"Biscuit\"."]));

    [Fact]
    public void NotesLine_ANoteTheRulesRefuse_IsLeftOut_AndTheLettersFollowWhatIsSent() =>
        Assert.Equal("Your notes on the player: (a) \"Hates hauling.\"; (b) \"Flies bounties.\".", NotesTable.Line(["Hates hauling.", "Lost 3 ships.", " ", "Flies bounties."]));

    [Fact]
    public void NotesLine_TheLongest_FitsTheBound_HoldsTenNotes_AndNoDigit()
    {
        var line = NotesTable.Line([.. Enumerable.Repeat(new string('"', NoteRules.Longest), NoteRules.MostNotes + 2)]);

        Assert.NotNull(line);
        Assert.True(line.Length <= NotesTable.Longest, $"{line.Length}");
        Assert.Contains("(j)", line, StringComparison.Ordinal);
        Assert.DoesNotMatch("[0-9]", line);
    }

    [Fact]
    public void Lines_AShipsEntryWithNoShip_IsLeftOut() =>
        Assert.Equal("The charts may be out of date.", BriefingTable.Lines(BriefingFacts.None with { ChartsDated = true, ShipDescription = "An entry." }));

    [Fact]
    public void Briefing_WithNothingKnown_IsNull() =>
        Assert.Null(LlmAllowList.Briefing(BriefingFacts.None, StateNow.None));

    [Fact]
    public void Briefing_WithOnlyTheState_IsTheNoteAndTheSituation() =>
        Assert.Equal("Now: on foot.", LlmAllowList.Briefing(BriefingFacts.None, new StateNow([], Situation.OnFoot)));

    [Fact]
    public void Lines_APlanet_NamesItOnce()
    {
        var facts = BriefingFacts.None with { Place = GameName.Of("Hurston"), Body = GameName.Of("Hurston"), System = GameName.Of("Stanton") };

        Assert.Equal("At \"Hurston\", in \"Stanton\".", BriefingTable.Lines(facts));
    }

    [Fact]
    public void Lines_ADescriptionWithNoPlace_IsLeftOut() =>
        Assert.Equal("Aboard \"Cutlass Black\".", BriefingTable.Lines(BriefingFacts.None with { Description = "An entry.", Ship = GameName.Of("Cutlass Black") }));

    [Fact]
    public void Lines_AQuoteInAName_CannotCloseItsQuotes() =>
        Assert.Equal("Aboard \"The 'Ship'\".", BriefingTable.Lines(BriefingFacts.None with { Ship = GameName.Of("The \"Ship\"") }));

    [Fact]
    public void Lines_TheLongestFacts_FitTheBound()
    {
        var name = GameName.Of(new string('n', 200));
        var facts = new BriefingFacts(name, GameName.Of(new string('b', 200)), GameName.Of(new string('s', 200)), new string('d', 500), name, ChartsDated: true, new string('e', 500));

        Assert.True(BriefingTable.Lines(facts)!.Length <= BriefingTable.Longest);
    }

    [Fact]
    public void Names_HoldsEachNameAndEachEntry_ButNoEntryWithNoPlaceOrShip()
    {
        Assert.Equal(["Everus Harbor", "Hurston", "Stanton", "A station in orbit of Hurston.", "Cutlass Black", "A light freighter."], Everything.Names);
        Assert.Empty((BriefingFacts.None with { Description = "An entry.", ShipDescription = "An entry." }).Names);
    }

    private static readonly SessionEvents FullSession = new(
        new SessionRun(SessionActivity.Contract, GameName.Of("Cutlass Black"), SessionOutcome.Profit),
        GameName.Of("Lorville"),
        new SessionLoss(GameName.Of("Cutlass Black"), SessionLossReason.Combat),
        Died: true);

    [Fact]
    public void Briefing_WithASession_PutsItAfterTheShip_AndBeforeTheNote()
    {
        var briefing = LlmAllowList.Briefing(Everything, new StateNow([new(StateNoteField.HeartRate, StateNoteBand.High)], Situation.InFlight, FullSession));

        Assert.Equal(
            "At \"Everus Harbor\", on \"Hurston\", in \"Stanton\". Its entry on the charts: \"A station in orbit of Hurston.\" " +
            "The charts may be out of date. Aboard \"Cutlass Black\". Its maker's entry: \"A light freighter.\" " +
            "This session's last run: a contract aboard \"Cutlass Black\", closed in profit. " +
            "Last stop this session: \"Lorville\". Ship lost this session: \"Cutlass Black\", in combat. The player died this session. " +
            "Not well now: heart rate high. Now: in flight.",
            briefing);
    }

    [Fact]
    public void Briefing_ASessionWithNothingYet_AddsNothing()
    {
        Assert.Null(LlmAllowList.Briefing(BriefingFacts.None, StateNow.None with { Session = SessionEvents.None }));
        Assert.Equal("Now: on foot.", LlmAllowList.Briefing(BriefingFacts.None, new StateNow([], Situation.OnFoot, SessionEvents.None)));
    }

    [Fact]
    public void SessionLines_EachEventAlone_IsItsOwnLine()
    {
        Assert.Equal("This session's last run: a trade run, closed at a loss.",
            SessionTable.Lines(SessionEvents.None with { LastRun = new(SessionActivity.Trade, null, SessionOutcome.Loss) }, null));
        Assert.Equal("This session's last run: mining aboard \"Prospector\", closed even.",
            SessionTable.Lines(SessionEvents.None with { LastRun = new(SessionActivity.Mining, GameName.Of("Prospector"), SessionOutcome.Even) }, null));
        Assert.Equal("Last stop this session: \"Lorville\".", SessionTable.Lines(SessionEvents.None with { LastStop = GameName.Of("Lorville") }, null));
        Assert.Equal("Ship lost this session: a ship.", SessionTable.Lines(SessionEvents.None with { Loss = new(null, null) }, null));
        Assert.Equal("Ship lost this session: \"Cutlass Black\", by self-destruct.",
            SessionTable.Lines(SessionEvents.None with { Loss = new(GameName.Of("Cutlass Black"), SessionLossReason.SelfDestruct) }, null));
        Assert.Equal("The player died this session.", SessionTable.Lines(SessionEvents.None with { Died = true }, null));
    }

    [Fact]
    public void SessionLines_TheLastStopWhereThePlayerIs_IsLeftOut() =>
        Assert.Null(SessionTable.Lines(SessionEvents.None with { LastStop = GameName.Of("Lorville") }, GameName.Of("Lorville")));

    [Fact]
    public void SessionLines_NoSession_IsNull() =>
        Assert.Null(SessionTable.Lines(null, null));

    [Fact]
    public void SessionLines_EveryWordOfTheTables_IsCovered()
    {
        Assert.All(Enum.GetValues<SessionActivity>(), activity => Assert.True(SessionTable.Activities.ContainsKey(activity)));
        Assert.All(Enum.GetValues<SessionOutcome>(), outcome => Assert.True(SessionTable.Outcomes.ContainsKey(outcome)));
        Assert.All(Enum.GetValues<SessionLossReason>(), reason => Assert.True(SessionTable.Reasons.ContainsKey(reason)));
    }

    [Fact]
    public void SessionLines_TheLongest_FitTheBound_AndHoldNoDigit()
    {
        var name = GameName.Of(new string('n', 200));
        var session = new SessionEvents(new SessionRun(SessionActivity.Contract, name, SessionOutcome.Profit), name, new SessionLoss(name, SessionLossReason.CriticalFailure), Died: true);

        var lines = SessionTable.Lines(session, null)!;

        Assert.True(lines.Length <= SessionTable.Longest);
        Assert.DoesNotContain(lines, char.IsAsciiDigit);
    }

    [Fact]
    public void SessionLines_AQuoteInAName_CannotCloseItsQuotes() =>
        Assert.Equal("Last stop this session: \"The 'Stop'\".", SessionTable.Lines(SessionEvents.None with { LastStop = GameName.Of("The \"Stop\"") }, null));

    [Fact]
    public void SessionNames_HoldEachNameWritten_AndNoLastStopWhereThePlayerIs()
    {
        Assert.Equal(["Cutlass Black", "Lorville", "Cutlass Black"], FullSession.Names(null));
        Assert.Equal(["Cutlass Black", "Cutlass Black"], FullSession.Names(GameName.Of("Lorville")));
    }

    [Fact]
    public void ReadBriefing_TheMadeUpStore_GivesWhereTheEntryAndTheShip_AndNothingElseOfNow()
    {
        using var store = new MadeUpStore();

        var facts = store.Tool.ReadBriefing();
        var lines = BriefingTable.Lines(facts)!;

        Assert.Equal(["Everus Harbor", "Hurston", "Stanton"], new[] { facts.Place, facts.Body, facts.System }.Select(n => n?.Text));
        Assert.StartsWith("A made-up station", facts.Description, StringComparison.Ordinal);
        Assert.Equal("Cutlass Black", facts.Ship?.Text);
        Assert.StartsWith("A made-up light freighter", facts.ShipDescription, StringComparison.Ordinal);
        Assert.Contains("Its maker's entry: \"A made-up light freighter", lines, StringComparison.Ordinal);
        Assert.False(facts.ChartsDated);

        // The fuel (40%), the target, the contracts held and the minutes since each was taken are left out.
        Assert.DoesNotContain(lines, char.IsAsciiDigit);
        Assert.DoesNotContain("Lorville", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("Crusader", lines, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadBriefing_TwoShipRecordsOfOneName_GiveTheEntryOfOneThatHasIt()
    {
        using var store = CrewStore.Open();
        var universe = new StoreRows(StoreTables.Universe);
        foreach (var (shipClass, stock, entry) in new[] { ("AAAA_Foo", StoreTables.Yes, (string?)null), ("BBBB_Foo", StoreTables.No, "A made-up runabout."), ("CCCC_Foo", StoreTables.No, null) })
        {
            universe.Add(StoreTables.Ships, shipClass, "Foo", "Foo", stock, "spaceship", null, null, null, null, null, null, null, null, null, null, null, null, null, entry);
        }

        store.Write(universe);
        var now = new StoreRows(StoreTables.Now);
        now.Add(StoreTables.State, null, null, null, "Foo", "BBBB_Foo", StoreTables.Yes, null, null, null, StoreTables.No, null, StoreTables.No);
        store.Write(now);
        using var connection = QueryViews.Open(store.Databases);

        Assert.Equal("A made-up runabout.", new StoreQueryTool(connection).ReadBriefing().ShipDescription);
    }

    [Fact]
    public void ReadBriefing_APlaceTheChartsDontHold_IsLeftOut_AndSoIsTheJurisdiction()
    {
        using var store = CrewStore.Open();
        var places = new PlaceIndex(new PlaceStore("LIVE", "made-up", "0.0", "0", DateTimeOffset.UnixEpoch,
        [
            new("Stanton", "Stanton", PlaceKind.System, null, true, new(0, 0, 0), [], []),
            new("Hurston", "Hurston", PlaceKind.Planet, "Stanton", true, new(1.2e10, 0, 0), [], []),
        ]));
        store.Write(PlacesAdapter.Rows(places));
        var now = new StoreRows(StoreTables.Now);
        now.Add(StoreTables.State, "Stop_Raw_From_The_Log", "Hurston", "Stanton", "Cutlass Black", "DRAK_Cutlass_Black", StoreTables.Yes, 0.4, null, null, StoreTables.No, "Hurston Dynamics Jurisdiction", StoreTables.Yes);
        store.Write(now);
        using var connection = QueryViews.Open(store.Databases, new PlaceFunctions(() => places).All);

        var facts = new StoreQueryTool(connection).ReadBriefing();

        Assert.Null(facts.Place);
        Assert.Equal("The charts may be out of date. Aboard \"Cutlass Black\".", BriefingTable.Lines(facts));
    }
}
