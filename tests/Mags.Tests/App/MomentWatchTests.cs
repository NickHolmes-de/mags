using Mags.App;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>
/// The moments' watch of docs/voice-callouts.md "Mags's Moments": each moment opening, the order when two open together,
/// the bounds, and each case of "When He Never Speaks", with a made-up clock and no game, ledger or LLM.
/// </summary>
public sealed class MomentWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 20, 0, 0, TimeSpan.Zero);

    private static readonly MomentNow Flying = new(InUniverse: true, Seated: true);
    private static readonly MomentNow LandedShip = new(InUniverse: true, Seated: true, Landed: true, InPort: true);
    private static readonly MomentNow AtLorville = LandedShip with { Stop = "lorville" };
    private static readonly MomentNow OnFootInPort = new(InUniverse: true, InPort: true);

    private readonly MomentWatch _watch;
    private MomentGate _gate = new();

    public MomentWatchTests() => _watch = new MomentWatch(() => _gate);

    [Fact]
    public void PlaceOfLoss_OpensOnceALandingAtTheStopOfAnEarlierLossHasSettled_OnceAStopASession()
    {
        _watch.Take(new MomentLossStops(new HashSet<string>(StringComparer.Ordinal) { "lorville" }));
        Tick(T0, Flying);
        Tick(T0.AddSeconds(1), AtLorville);

        Assert.Empty(Tick(T0.AddSeconds(30), AtLorville));
        Assert.Equal([Opened(Moment.PlaceOfLoss)], Tick(T0.AddSeconds(31), AtLorville));

        Tick(T0.AddMinutes(1), Flying);
        Tick(T0.AddMinutes(2), AtLorville);
        Assert.Empty(Tick(T0.AddMinutes(3), AtLorville));
    }

    [Fact]
    public void PlaceOfLoss_NotAtALossesStop_OrAtAStopTheStoreDoesNotName_OpensNothing()
    {
        _watch.Take(new MomentLossStops(new HashSet<string>(StringComparer.Ordinal) { "lorville" }));
        Tick(T0, Flying);
        Tick(T0.AddSeconds(1), LandedShip with { Stop = "area18" });
        Assert.Empty(Tick(T0.AddMinutes(1), LandedShip with { Stop = "area18" }));

        Tick(T0.AddMinutes(2), Flying);
        Tick(T0.AddMinutes(3), LandedShip);
        Assert.Empty(Tick(T0.AddMinutes(4), LandedShip));
    }

    [Fact]
    public void ALanding_ThatBouncesOrIsNotFromFlight_OpensNothing()
    {
        _watch.Take(new MomentLossStops(new HashSet<string>(StringComparer.Ordinal) { "lorville" }));
        Tick(T0, AtLorville);
        Assert.Empty(Tick(T0.AddMinutes(1), AtLorville));

        Tick(T0.AddMinutes(2), Flying);
        Tick(T0.AddMinutes(3), AtLorville);
        Tick(T0.AddMinutes(3).AddSeconds(10), Flying);
        Tick(T0.AddMinutes(3).AddSeconds(20), AtLorville);
        Assert.Empty(Tick(T0.AddMinutes(3).AddSeconds(49), AtLorville));
        Assert.Equal([Opened(Moment.PlaceOfLoss)], Tick(T0.AddMinutes(3).AddSeconds(50), AtLorville));
    }

    [Fact]
    public void CloseCall_AfterTheFuelLowInFlight_OpensOnceTheLandingHasSettled()
    {
        Tick(T0, Flying with { FuelLow = true });
        Tick(T0.AddSeconds(10), Flying);
        Tick(T0.AddSeconds(20), LandedShip);

        Assert.Equal([Opened(Moment.CloseCall)], Tick(T0.AddSeconds(50), LandedShip));
    }

    [Fact]
    public void CloseCall_AfterTheFuelLow_OpensOnceARefillHasSettled_AndARefillAloneOpensNothing()
    {
        _watch.Take(new MomentRefilled(T0));
        Assert.Empty(Tick(T0.AddMinutes(1), Flying));

        Tick(T0.AddMinutes(2), Flying with { FuelLow = true });
        _watch.Take(new MomentRefilled(T0.AddMinutes(3)));
        Assert.Empty(Tick(T0.AddMinutes(3).AddSeconds(29), Flying));
        Assert.Equal([Opened(Moment.CloseCall)], Tick(T0.AddMinutes(3).AddSeconds(30), Flying));
    }

    [Fact]
    public void CloseCall_WhoseLandingDidNotSettle_IsForgottenAtTheNextTakeOff()
    {
        Tick(T0, Flying with { FuelLow = true });
        Tick(T0.AddSeconds(10), LandedShip);
        Tick(T0.AddSeconds(20), new MomentNow(InUniverse: true));
        Tick(T0.AddMinutes(30), LandedShip);
        Tick(T0.AddMinutes(31), Flying);
        Tick(T0.AddMinutes(40), LandedShip);

        Assert.Empty(Tick(T0.AddMinutes(41), LandedShip));
    }

    [Fact]
    public void FightOver_OpensTwoMinutesAfterTheLastFireLight_Seated()
    {
        Tick(T0, Flying with { FireLit = true });
        Tick(T0.AddSeconds(5), Flying);

        Assert.Empty(Tick(T0.AddSeconds(119), Flying));
        Assert.Equal([Opened(Moment.FightOver)], Tick(T0.AddSeconds(120), Flying));
    }

    [Fact]
    public void FightOver_WithADeathSince_OrNotSeated_OrNeverSeatedUnderFire_OpensNothing()
    {
        Tick(T0, Flying with { FireLit = true });
        Assert.Empty(Tick(T0.AddMinutes(3), Flying with { LastDied = T0.AddMinutes(1) }));

        Tick(T0.AddMinutes(10), Flying with { FireLit = true });
        Assert.Empty(Tick(T0.AddMinutes(13), new MomentNow(InUniverse: true)));

        Tick(T0.AddMinutes(20), new MomentNow(InUniverse: true, FireLit: true));
        Assert.Empty(Tick(T0.AddMinutes(23), Flying));
    }

    [Fact]
    public void BackInPort_OpensAtALandingSettledAtAStop_TenMinutesAfterTheTakeOff()
    {
        Tick(T0, AtLorville);
        Tick(T0.AddSeconds(1), Flying);
        Tick(T0.AddMinutes(10).AddSeconds(1), AtLorville);

        Assert.Equal([Opened(Moment.BackInPort)], Tick(T0.AddMinutes(10).AddSeconds(31), AtLorville));
    }

    [Fact]
    public void BackInPort_AfterAHop_OrAtNoStopTheStoreNames_OpensNothing()
    {
        Tick(T0, AtLorville);
        Tick(T0.AddSeconds(1), Flying);
        Tick(T0.AddMinutes(5), AtLorville);
        Assert.Empty(Tick(T0.AddMinutes(6), AtLorville));

        Tick(T0.AddMinutes(7), Flying);
        Tick(T0.AddMinutes(30), LandedShip);
        Assert.Empty(Tick(T0.AddMinutes(31), LandedShip));
    }

    [Fact]
    public void LongQuiet_OpensAfterTwentyMinutesInPort_OnceAStay()
    {
        Tick(T0, OnFootInPort);

        Assert.Empty(Tick(T0.AddMinutes(19), OnFootInPort));
        Assert.Equal([Opened(Moment.LongQuiet)], Tick(T0.AddMinutes(20), OnFootInPort));
        Assert.Empty(Tick(T0.AddMinutes(45), OnFootInPort));

        Tick(T0.AddMinutes(46), new MomentNow(InUniverse: true));
        Tick(T0.AddMinutes(47), OnFootInPort);
        Assert.Equal([Opened(Moment.LongQuiet)], Tick(T0.AddMinutes(67), OnFootInPort));
    }

    [Fact]
    public void LongQuiet_CountsFromTheLastThingSaid_OrTheLastExchange()
    {
        Tick(T0, OnFootInPort);
        _watch.Take(new MomentSaid(T0.AddMinutes(5)));
        Assert.Empty(Tick(T0.AddMinutes(20), OnFootInPort));

        _watch.Take(new MomentExchange(T0.AddMinutes(21), InFlight: true));
        Assert.Empty(Tick(T0.AddMinutes(25), OnFootInPort));
        _watch.Take(new MomentExchange(T0.AddMinutes(22), InFlight: false));
        Assert.Empty(Tick(T0.AddMinutes(41), OnFootInPort));
        Assert.Equal([Opened(Moment.LongQuiet)], Tick(T0.AddMinutes(42), OnFootInPort));
    }

    [Fact]
    public void SessionStart_OpensTwoMinutesAfterTheSessionStarted_Once()
    {
        var inSession = new MomentNow(InUniverse: true, Session: T0);
        Assert.Empty(Tick(T0.AddSeconds(119), inSession));
        Assert.Equal([Opened(Moment.SessionStart)], Tick(T0.AddMinutes(2), inSession));
        Assert.Empty(Tick(T0.AddMinutes(30), inSession));
    }

    [Fact]
    public void SessionStart_ForASessionLongUnderWay_OpensNothing()
    {
        Assert.Empty(Tick(T0.AddMinutes(15), new MomentNow(InUniverse: true, Session: T0)));
    }

    [Fact]
    public void TwoTogether_OpenTheFirstInTheTablesOrder_AndDropTheRest()
    {
        _watch.Take(new MomentLossStops(new HashSet<string>(StringComparer.Ordinal) { "lorville" }));
        Tick(T0, AtLorville);
        Tick(T0.AddSeconds(1), Flying with { FuelLow = true });
        Tick(T0.AddMinutes(15), AtLorville);

        Assert.Equal(
            [Opened(Moment.PlaceOfLoss), new MomentDue(Moment.CloseCall, MomentRule.OneAtATime), new MomentDue(Moment.BackInPort, MomentRule.OneAtATime)],
            Tick(T0.AddMinutes(15).AddSeconds(30), AtLorville));
    }

    [Fact]
    public void TwoTogether_WithTheFirstDropped_DropTheRestByTheSameRule()
    {
        _gate = new MomentGate(Silent: true);
        Tick(T0, AtLorville);
        Tick(T0.AddSeconds(1), Flying with { FuelLow = true });
        Tick(T0.AddMinutes(15), AtLorville);

        Assert.Equal(
            [new MomentDue(Moment.CloseCall, MomentRule.Silent), new MomentDue(Moment.BackInPort, MomentRule.Silent)],
            Tick(T0.AddMinutes(15).AddSeconds(30), AtLorville));
    }

    [Fact]
    public void Bounds_AtMostFourInAnHour_AndTenMinutesApart()
    {
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0));
        Assert.Equal([new MomentDue(Moment.FightOver, MomentRule.Gap)], Fight(T0.AddMinutes(5)));
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(10)));
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(20)));
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(30)));
        Assert.Equal([new MomentDue(Moment.FightOver, MomentRule.Hourly)], Fight(T0.AddMinutes(45)));
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(60)));
    }

    [Theory]
    [InlineData(nameof(MomentGate.Held), nameof(MomentRule.Held))]
    [InlineData(nameof(MomentGate.AnswerBusy), nameof(MomentRule.Exchange))]
    [InlineData(nameof(MomentGate.DebriefBusy), nameof(MomentRule.Debrief))]
    [InlineData(nameof(MomentGate.CalloutBusy), nameof(MomentRule.Callout))]
    [InlineData(nameof(MomentGate.Silent), nameof(MomentRule.Silent))]
    [InlineData(nameof(MomentGate.VoiceLoaded), nameof(MomentRule.NoVoice))]
    [InlineData(nameof(MomentGate.KeySet), nameof(MomentRule.NoKey))]
    [InlineData(nameof(MomentGate.Wanted), nameof(MomentRule.Switch))]
    public void AMomentDue_IsDroppedByEachRuleOfTheGate_AndNotCountedInTheBounds(string failing, string dropping)
    {
        var rule = Enum.Parse<MomentRule>(dropping);
        _gate = failing switch
        {
            nameof(MomentGate.Held) => new MomentGate(Held: true),
            nameof(MomentGate.AnswerBusy) => new MomentGate(AnswerBusy: true),
            nameof(MomentGate.DebriefBusy) => new MomentGate(DebriefBusy: true),
            nameof(MomentGate.CalloutBusy) => new MomentGate(CalloutBusy: true),
            nameof(MomentGate.Silent) => new MomentGate(Silent: true),
            nameof(MomentGate.VoiceLoaded) => new MomentGate(VoiceLoaded: false),
            nameof(MomentGate.KeySet) => new MomentGate(KeySet: false),
            _ => new MomentGate(Wanted: false),
        };

        Assert.Equal([new MomentDue(Moment.FightOver, rule)], Fight(T0));

        _gate = new MomentGate();
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(1)));
    }

    [Fact]
    public void AMomentDue_InTrouble_IsDropped()
    {
        Tick(T0, OnFootInPort);

        Assert.Equal([new MomentDue(Moment.LongQuiet, MomentRule.Trouble)], Tick(T0.AddMinutes(20), OnFootInPort with { Trouble = true }));
    }

    [Fact]
    public void AMomentDue_OverAnExchangeInFlight_OrOneEndedInTheLastTwoMinutes_IsDropped()
    {
        _watch.Take(new MomentExchange(T0, InFlight: true));
        Assert.Equal([new MomentDue(Moment.FightOver, MomentRule.Exchange)], Fight(T0));

        _watch.Take(new MomentExchange(T0.AddMinutes(10), InFlight: false));
        Assert.Equal([new MomentDue(Moment.FightOver, MomentRule.Exchange)], Fight(T0.AddMinutes(9)));
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(10)));
    }

    [Fact]
    public void AnExchangeEndingAfterTheNextBegan_LeavesTheNextInFlight()
    {
        _watch.Take(new MomentExchange(T0, InFlight: true));
        _watch.Take(new MomentExchange(T0.AddSeconds(5), InFlight: true));
        _watch.Take(new MomentExchange(T0.AddSeconds(6), InFlight: false));

        Assert.Equal([new MomentDue(Moment.FightOver, MomentRule.Exchange)], Fight(T0.AddMinutes(10)));

        _watch.Take(new MomentExchange(T0.AddMinutes(20), InFlight: false));
        Assert.Equal([Opened(Moment.FightOver)], Fight(T0.AddMinutes(30)));
    }

    [Fact]
    public void OutOfTheUniverse_ALandingWaitingToSettle_IsForgotten()
    {
        _watch.Take(new MomentLossStops(new HashSet<string>(StringComparer.Ordinal) { "lorville" }));
        Tick(T0, Flying);
        Tick(T0.AddSeconds(1), AtLorville);
        Tick(T0.AddSeconds(10), MomentNow.Away);

        Assert.Empty(Tick(T0.AddMinutes(1), AtLorville));
    }

    [Fact]
    public void Words_SayEveryRule_AndNoMoment()
    {
        foreach (var rule in Enum.GetValues<MomentRule>())
        {
            var words = MomentWatch.Words(rule);
            Assert.False(string.IsNullOrWhiteSpace(words));
            Assert.DoesNotContain(Enum.GetNames<Moment>(), name => words.Contains(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static MomentDue Opened(Moment moment) => new(moment, null);

    private IReadOnlyList<MomentDue> Tick(DateTimeOffset at, MomentNow now) => _watch.Take(new MomentTick(at, now));

    /// <summary>A fire light lit at <paramref name="at"/> and out a second later, and the tick two minutes after the last lit.</summary>
    private IReadOnlyList<MomentDue> Fight(DateTimeOffset at)
    {
        Tick(at, Flying with { FireLit = true });
        Tick(at.AddSeconds(1), Flying);
        return Tick(at + MomentWatch.FightOverAfter, Flying);
    }
}
