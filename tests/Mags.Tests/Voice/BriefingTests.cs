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
        ChartsDated: true);

    [Fact]
    public void Briefing_WithEverything_HoldsWhereTheEntryTheChartsAndTheShip_ThenTheNoteAndTheSituation()
    {
        var briefing = LlmAllowList.Briefing(Everything, new StateNow([new(StateNoteField.HeartRate, StateNoteBand.High)], Situation.InFlight));

        Assert.Equal(
            "At \"Everus Harbor\", on \"Hurston\", in \"Stanton\". Its entry on the charts: \"A station in orbit of Hurston.\" " +
            "The charts may be out of date. Aboard \"Cutlass Black\". Not well now: heart rate high. Now: in flight.",
            briefing);
    }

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
        var facts = new BriefingFacts(name, GameName.Of(new string('b', 200)), GameName.Of(new string('s', 200)), new string('d', 500), name, ChartsDated: true);

        Assert.True(BriefingTable.Lines(facts)!.Length <= BriefingTable.Longest);
    }

    [Fact]
    public void Names_HoldsEachNameAndTheEntry_ButNoEntryWithNoPlace()
    {
        Assert.Equal(["Everus Harbor", "Hurston", "Stanton", "A station in orbit of Hurston.", "Cutlass Black"], Everything.Names);
        Assert.Empty((BriefingFacts.None with { Description = "An entry." }).Names);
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
        Assert.False(facts.ChartsDated);

        // The fuel (40%), the target, the contracts held and the minutes since each was taken are left out.
        Assert.DoesNotContain(lines, char.IsAsciiDigit);
        Assert.DoesNotContain("Lorville", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("Crusader", lines, StringComparison.Ordinal);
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
