using Mags.GameData.Extraction;
using static Mags.Tests.GameData.Extraction.TestContracts;

namespace Mags.Tests.GameData.Extraction;

/// <summary>The contracts' extraction over a made-up DataForge database (DEV-7).</summary>
public sealed class ContractsExtractionTests
{
    private readonly TestContracts _test = new();
    private readonly Guid _intersec;
    private readonly Guid _factionLadder;
    private readonly Guid _affinity;
    private readonly Guid _contractor;
    private readonly Guid _elite;
    private readonly Guid _nyx;
    private readonly Guid _levski;
    private readonly HashSet<string> _places = new(["StarMapObject.Nyx", "StarMapObject.Levski"], StringComparer.Ordinal);

    public ContractsExtractionTests()
    {
        _intersec = _test.Faction("InterSec", "InterSec Defense Solutions");
        var neutral = _test.Standing("Rank0", "Neutral", 0);
        _contractor = _test.Standing("Rank2", "Contractor", 2200);
        _elite = _test.Standing("Rank6", "Elite Contractor", 95250);
        _factionLadder = _test.Ladder("FactionReputationScope", "Reputation", neutral, _contractor, _elite);
        _affinity = _test.Ladder("Affinity", "Affinity", _test.Standing("Affinity0", "Acquaintance", 0));
        _nyx = _test.Place("Nyx");
        _levski = _test.Place("Levski");
    }

    private ContractsResult Build()
    {
        var (records, names) = _test.Build();
        return ContractsExtraction.Build(records, names, _places);
    }

    private ExtractedContract Only() => Assert.Single(Build().Contracts);

    private void Career(params Spec[] contracts) => _test.Career("InterSec_KillShip", _intersec, _factionLadder, [], contracts);

    [Fact]
    public void Build_ACareerContract_GetsItsFactionLadderAndRangeOfStandings()
    {
        var bounty = _test.Template("Bounty");
        var spec = new Spec("InterSec_Bounty_Nyx_Hard", Template: bounty, Min: _contractor, Max: _elite);
        Career(spec);

        var contract = Only();

        Assert.Equal(
            (spec.Id.ToString("D"), "InterSec_Bounty_Nyx_Hard", "Bounty", "InterSec", "FactionReputationScope", "Rank2", "Rank6"),
            (contract.Id, contract.Name, contract.Kind, contract.Faction, contract.Ladder, contract.MinStanding, contract.MaxStanding));
    }

    [Fact]
    public void Build_AContractsArea_IsALocalitysPlacesOnceByTheirKeys()
    {
        var locality = _test.Locality("Nyx", _nyx, _levski, _nyx, _test.Place("Gone"));
        _test.Career("InterSec_KillShip", _intersec, _factionLadder, [_test.CrimeStat(), _test.InLocality(locality)], [new Spec("InterSec_Bounty_Nyx_Easy")]);

        var result = Build();

        Assert.Equal(["MissionLocality.Nyx"], Assert.Single(result.Contracts).Areas);
        Assert.Equal([new("MissionLocality.Nyx", "StarMapObject.Nyx"), new("MissionLocality.Nyx", "StarMapObject.Levski")], result.Areas);
        Assert.Equal(1, result.UnknownPlaces);
    }

    [Fact]
    public void Build_APlaceAContractNamesAlone_IsAnAreaOfItself()
    {
        Career(new Spec("InterSec_Levski", Prerequisites: [_test.AtLocation(_levski)]));

        var result = Build();

        Assert.Equal(["StarMapObject.Levski"], Assert.Single(result.Contracts).Areas);
        Assert.Equal(new ExtractedArea("StarMapObject.Levski", "StarMapObject.Levski"), Assert.Single(result.Areas));
    }

    [Fact]
    public void Build_ATitlesToken_IsLeftOut()
    {
        Career(
            new Spec("Bounty", Title: "Bounty: ~mission(TargetName)"),
            new Spec("OnlyToken", Title: "~mission(Location)"),
            new Spec("NoTitle"));

        Assert.Equal(["Bounty", null, null], Build().Contracts.Select(c => c.Title));
    }

    [Fact]
    public void Build_AFixedReputation_IsItsFactionsOnItsLadder_AndOneTakenAwayIsBelowZero()
    {
        Career(
            new Spec("Hard", Results: [_test.Reputation(_intersec, _affinity, 50), _test.Reputation(_intersec, _factionLadder, 200)]),
            new Spec("Betrayal", Results: [_test.Reputation(_intersec, _factionLadder, -190500)]));

        Assert.Equal([200L, -190500L], Build().Contracts.Select(c => c.GivesReputation));
    }

    [Fact]
    public void Build_NoReputation_IsZero_AndACalculatedOneIsNotKnown()
    {
        Career(new Spec("None"), new Spec("Calculated", Results: [_test.Calculated(_intersec)]));

        Assert.Equal([0L, null], Build().Contracts.Select(c => c.GivesReputation));
    }

    [Fact]
    public void Build_AListContract_HasNoFactionAndTakesItsFirstReputation()
    {
        _test.List("Wikelo", [], new Spec("Wikelo_Trade", Results: [_test.Reputation(_intersec, _affinity, 75)]));

        var contract = Only();

        Assert.Equal((null, null, null, 75L), (contract.Faction, contract.Ladder, contract.MinStanding, contract.GivesReputation));
    }

    [Fact]
    public void Build_APool_KeepsItsChance()
    {
        var pool = _test.Ships.Pool("Pool_Escort");
        Career(new Spec("Escort", Results: [_test.Pool(pool, 0.25f)]));

        Assert.Equal(new ExtractedContractPool("Pool_Escort", 0.25), Assert.Single(Only().Pools));
    }

    [Fact]
    public void Build_AContractOrHandlerNotForRelease_IsLeftOut()
    {
        Career(new Spec("Released"), new Spec("Held", Released: false));
        _test.Career("Held_Handler", _intersec, _factionLadder, [], [new Spec("InAHeldHandler")], released: false);

        Assert.Equal(["Released"], Build().Contracts.Select(c => c.Name));
    }

    [Fact]
    public void Build_AnIntroContract_IsKeptBesideTheCareers()
    {
        _test.Career("InterSec_KillShip", _intersec, _factionLadder, [], [new Spec("Career")], intro: [new Spec("Intro")]);

        Assert.Equal(["Career", "Intro"], Build().Contracts.Select(c => c.Name));
    }

    [Fact]
    public void Build_TheLadders_KeepTheirStandingsInOrder_AndAPlaceholdersIsLeftOutWithItsReferences()
    {
        var band = _test.Ladder("Faction_Band_A", "Band", _test.Standing("Band0", "<= PLACEHOLDER =>", 0), Guid.NewGuid());
        _test.Career("Band_Generator", _intersec, band, [], [new Spec("OnABand")]);

        var result = Build();

        Assert.Equal(["FactionReputationScope", "Affinity"], result.Ladders.Select(l => l.Ladder));
        Assert.Null(Assert.Single(result.Contracts).Ladder);
        Assert.Equal(0, result.MissingRecords);
        Assert.Equal(
            [("Rank0", "Neutral", 0L), ("Rank2", "Contractor", 2200L), ("Rank6", "Elite Contractor", 95250L)],
            result.Standings.Where(s => s.Ladder == "FactionReputationScope").Select(s => (s.Standing, s.Name, s.MinReputation)));
    }

    [Fact]
    public void Build_AFactionWithoutText_HasNoName()
    {
        _test.Faction("Iasi", null);

        Assert.Equal([new("InterSec", "InterSec Defense Solutions"), new("Iasi", null)], Build().Factions);
    }

    [Fact]
    public void Build_AFactionsDescription_IsTheKeyBesideItsNamesWithoutTheSentencesThatHoldADigit()
    {
        _test.LoreFaction("Covalex", "Covalex", "Covalex", "A hauling company.\\nFounded in 2900. It contracts <EM4>independent</EM4> pilots.");
        _test.LoreFaction("Adagio", "Adagio", "Adagio Holdings", "A salvage company.", "_RepUI_DisplayName");

        var factions = Build().Factions;

        Assert.Equal("A hauling company. It contracts independent pilots.", factions.Single(f => f.Faction == "Covalex").Description);
        Assert.Equal("A salvage company.", factions.Single(f => f.Faction == "Adagio").Description);
    }

    [Fact]
    public void Build_TwoFactionsOfOneName_OnlyTheFirstKeepsItsDescription()
    {
        _test.LoreFaction("Covalex", "Covalex", "Covalex", "A hauling company.");
        _test.LoreFaction("Covalex_Old", "CovalexOld", "Covalex", "An older hauling company.");

        Assert.Equal(["A hauling company.", null], Build().Factions.Where(f => f.Name == "Covalex").Select(f => f.Description));
    }

    [Fact]
    public void Build_AFactionWithNoDescriptionKeyOrText_HasNone()
    {
        _test.LoreFaction("Covalex", "Covalex", "Covalex", null);

        Assert.All(Build().Factions, f => Assert.Null(f.Description));
    }

    [Theory]
    [InlineData("@Covalex_RepUI_Name", "@Covalex_RepUI_Description")]
    [InlineData("@Adagio_RepUI_DisplayName", "@Adagio_RepUI_Description")]
    [InlineData("@mg_battaglia_contractor", null)]
    [InlineData("@_RepUI_Name", null)]
    [InlineData("Covalex_RepUI_Name", null)]
    public void DescriptionKey_IsTheNameKeysPrefixWithTheDescriptionsEnd(string nameKey, string? expected) =>
        Assert.Equal(expected, ContractsExtraction.DescriptionKey(nameKey));

    [Fact]
    public void Build_AReferenceToNoRecord_IsCounted_AndAGeneratorItCantRead()
    {
        var gone = Guid.NewGuid();
        Career(new Spec("Missing", Template: gone, Min: gone, Results: [_test.Reputation(_intersec, _factionLadder, gone), _test.Pool(gone, 1)]));
        _test.ChangedGenerator("Changed");

        var result = Build();

        var contract = Assert.Single(result.Contracts);
        Assert.Equal((null, null, null), (contract.Kind, contract.MinStanding, contract.GivesReputation));
        Assert.Empty(contract.Pools);
        Assert.Equal((4, 1), (result.MissingRecords, result.UnreadableRecords));
    }

    [Fact]
    public void Build_AHandlersFactionTheDatabaseLacks_TakesNoOtherFactionsReputation()
    {
        var other = _test.Faction("Other", "Other");
        _test.Career("Lost", Guid.NewGuid(), _factionLadder, [], [new Spec("Lost_Contract", Results: [_test.Reputation(other, _factionLadder, 50)])]);

        var contract = Only();

        Assert.Equal((null, null), (contract.Faction, contract.GivesReputation));
    }

    private LegacySpec Hauling(string name, string comparison = "GreaterThanOrEqualTo", Guid? standing = null) =>
        new(name, Faction: _intersec, Ladder: _factionLadder, Comparison: comparison, Standing: standing ?? _contractor);

    private void Legacy(params LegacySpec[] contracts) => _test.Legacy("Legacy_Hauling", contracts);

    [Fact]
    public void Build_ALegacyContract_TakesItsEntrysFactionLadderTitleKindAndArea()
    {
        var spec = Hauling("HaulCargo_AToB") with { Title = "Hauling: ~mission(Location)", Kind = _test.MissionType("Hauling_Planetary"), Place = _levski };
        Legacy(spec);

        var result = Build();

        var contract = Assert.Single(result.Contracts);
        Assert.Equal(
            (spec.Id.ToString("D"), "HaulCargo_AToB", "Hauling", "Hauling_Planetary", "InterSec", "FactionReputationScope"),
            (contract.Id, contract.Name, contract.Title, contract.Kind, contract.Faction, contract.Ladder));
        Assert.Equal(["StarMapObject.Levski"], contract.Areas);
        Assert.Equal(new ExtractedArea("StarMapObject.Levski", "StarMapObject.Levski"), Assert.Single(result.Areas));
        Assert.Empty(contract.Pools);
    }

    [Fact]
    public void Build_ALegacyContractsLocality_IsItsArea_AndAPlaceThePlacesLackIsCounted()
    {
        var locality = _test.Locality("Nyx", _nyx);
        Legacy(Hauling("InNyx") with { Locality = locality }, Hauling("AtGone") with { Place = _test.Place("Gone") });

        var result = Build();

        Assert.Equal([["MissionLocality.Nyx"], []], result.Contracts.Select(c => c.Areas));
        Assert.Equal(1, result.UnknownPlaces);
    }

    [Fact]
    public void Build_ALegacyContractAtLeastAStanding_IsOfferedThroughTheLastOfItsLadder_AndOneEqualToItAtItAlone()
    {
        Legacy(Hauling("AtLeast"), Hauling("Equal", "EqualTo"));

        Assert.Equal([("Rank2", "Rank6"), ("Rank2", "Rank2")], Build().Contracts.Select(c => (c.MinStanding, c.MaxStanding)));
    }

    [Fact]
    public void Build_ALegacyContractsOtherComparisonOrRequirements_GiveNoStandings_AndAreCountedAsUnreadable()
    {
        Legacy(Hauling("Less", "LessThan"), Hauling("Two") with { Requirements = 2 }, Hauling("None") with { Requirements = 0 });

        var result = Build();

        Assert.Equal(
            [("Less", "InterSec", null, null), ("Two", null, null, null), ("None", null, null, null)],
            result.Contracts.Select(c => (c.Name, c.Faction, c.MinStanding, c.MaxStanding)));
        Assert.Equal(3, result.UnreadableRecords);
    }

    [Fact]
    public void Build_ALegacyContractsRequirementItCantRead_TakesNoFactionsReputation()
    {
        Legacy(Hauling("Two") with { Requirements = 2, Rewards = [[(_intersec, _factionLadder, 500)]] }, Hauling("NoneGiven") with { Requirements = 2 });

        Assert.Equal([null, 0L], Build().Contracts.Select(c => c.GivesReputation));
    }

    [Fact]
    public void Build_ALegacyContractOnAPlaceholdersLadder_HasNoLadderOrStandings()
    {
        var band = _test.Ladder("Faction_Band_A", "Band", _test.Standing("Band0", "<= PLACEHOLDER =>", 0));
        Legacy(Hauling("OnABand") with { Ladder = band }, Hauling("EqualOnABand", "EqualTo") with { Ladder = band });

        Assert.Equal([(null, null, null), (null, null, null)], Build().Contracts.Select(c => (c.Ladder, c.MinStanding, c.MaxStanding)));
    }

    [Fact]
    public void Build_ALegacyHandlersOwnAvailability_GivesNoAreaAndCountsNoPlace()
    {
        _test.Legacy("Legacy_Hauling", [Hauling("Kept")], areas: [_test.AtLocation(_levski), _test.AtLocation(_test.Place("Gone"))]);

        var result = Build();

        Assert.Empty(Assert.Single(result.Contracts).Areas);
        Assert.Empty(result.Areas);
        Assert.Equal(0, result.UnknownPlaces);
    }

    [Fact]
    public void Build_ALegacyContractsReputation_IsItsOwnFromTheFirstListThatHoldsOne()
    {
        Legacy(
            Hauling("Rewarded") with { Rewards = [[], [(_intersec, _affinity, 50), (_intersec, _factionLadder, 300)], [(_intersec, _factionLadder, 999)]] },
            Hauling("Unrewarded"));

        Assert.Equal([300L, 0L], Build().Contracts.Select(c => c.GivesReputation));
    }

    [Fact]
    public void Build_ALegacyContractsFactionTheDatabaseLacks_GivesNoReputationAndIsCounted()
    {
        var other = _test.Faction("Other", "Other");
        Legacy(Hauling("Lost") with { Faction = Guid.NewGuid(), Rewards = [[(other, _factionLadder, 50)]] });

        var result = Build();

        Assert.Equal((null, null), (Assert.Single(result.Contracts).Faction, result.Contracts[0].GivesReputation));
        Assert.Equal(1, result.MissingRecords);
    }

    [Fact]
    public void Build_ALegacyContractHeldBackByItselfItsEntryOrItsHandler_IsLeftOut()
    {
        Legacy(Hauling("Released"), Hauling("Held") with { Released = false }, Hauling("EntryHeld") with { EntryReleased = false });
        _test.Legacy("Held_Handler", [Hauling("InAHeldHandler")], released: false);

        Assert.Equal(["Released"], Build().Contracts.Select(c => c.Name));
    }

    [Fact]
    public void Build_ALegacyContractWithNoEntryOrOneItCantRead_IsLeftOutAndCounted_AndTheOthersKept()
    {
        Legacy(
            Hauling("Kept"),
            Hauling("NoEntry") with { Entry = Guid.Empty },
            Hauling("MissingEntry") with { Entry = Guid.NewGuid() },
            Hauling("Changed") with { Changed = true });

        var result = Build();

        Assert.Equal(["Kept"], result.Contracts.Select(c => c.Name));
        Assert.Equal((2, 1), (result.MissingRecords, result.UnreadableRecords));
    }

    [Fact]
    public void Build_AHandlerWithNoReleasedContract_GivesNoAreaAndCountsNoPlace()
    {
        _test.Career("Held", _intersec, _factionLadder, [_test.AtLocation(_levski), _test.AtLocation(_test.Place("Gone"))], [new Spec("Held_Contract", Released: false)]);

        var result = Build();

        Assert.Empty(result.Areas);
        Assert.Equal(0, result.UnknownPlaces);
    }
}
