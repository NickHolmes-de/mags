using Mags.App;
using Mags.GameState;
using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.Tests.App;

/// <summary>
/// The situation of docs/voice-llm-briefing.md "The Situation": each one, the order between them, none with no
/// stream, the time a fire warning was last lit, the fuel's latch, and that only its fixed words can leave (DATA-17).
/// </summary>
public sealed class SituationWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly ShipNow Flying = new("DRAK_Cutlass_Black");
    private static readonly ShipNow LandedShip = new("DRAK_Cutlass_Black", Landed: true);
    private static readonly ShipNow OnFoot = new(Ship: null);

    private readonly SituationWatch _watch = new(new FixedTime(T0));

    [Fact]
    public void NoStream_GivesNone_WhateverElseHolds()
    {
        Lit("hit", T0);
        _watch.Died(T0);
        _watch.Hydrogen(T0, 3);

        Assert.Null(_watch.Of(null, GameSignals.Inside, T0));
    }

    [Fact]
    public void WithNothingElse_ASeatedShipIsInFlight_LandedIsInPort_AndOnFootIsOnFootOrInPortInAnArmisticeZone()
    {
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, GameSignals.Inside, T0));
        Assert.Equal(Situation.InPort, _watch.Of(LandedShip, null, T0));
        Assert.Equal(Situation.OnFoot, _watch.Of(OnFoot, null, T0));
        Assert.Equal(Situation.OnFoot, _watch.Of(OnFoot, GameSignals.Outside, T0));
        Assert.Equal(Situation.InPort, _watch.Of(OnFoot, GameSignals.Inside, T0));
    }

    [Theory]
    [InlineData("hit")]
    [InlineData("misl")]
    public void AFireWarningLit_IsUnderFire_WhileLitAndFor60SecondsAfter_SeatedOnly(string key)
    {
        Lit(key, T0);
        Assert.Equal(Situation.UnderFire, _watch.Of(Flying, null, T0.AddMinutes(5)));
        Assert.Equal(Situation.OnFoot, _watch.Of(OnFoot, null, T0));

        _watch.Warning(key, new SignalValue("nominal", SignalSource.Telemetry, T0.AddMinutes(5)));
        Assert.Equal(Situation.UnderFire, _watch.Of(Flying, null, T0.AddMinutes(6)));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0.AddMinutes(6).AddSeconds(1)));
    }

    [Fact]
    public void AFireWarningGoneUnknown_IsOutFromTheClocksNow_AndOneNotShownByTelemetryIsNotLit()
    {
        _watch.Warning("hit", new SignalValue("major", SignalSource.Assumed, T0));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0));

        Lit("hit", T0.AddMinutes(-10));
        _watch.Warning("hit", null);
        Assert.Equal(Situation.UnderFire, _watch.Of(Flying, null, T0.AddSeconds(60)));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0.AddSeconds(61)));
    }

    [Fact]
    public void ADeath_IsJustDied_For10Minutes()
    {
        _watch.Died(T0);

        Assert.Equal(Situation.JustDied, _watch.Of(OnFoot, null, T0.AddMinutes(10)));
        Assert.Equal(Situation.OnFoot, _watch.Of(OnFoot, null, T0.AddMinutes(10).AddSeconds(1)));
    }

    [Fact]
    public void ARiseOfTheBalance_IsJustPaid_For5Minutes_ButNotTheFirstBalanceNorAFall()
    {
        _watch.Balance(new ReadingValue(1000, T0));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0));
        _watch.Balance(new ReadingValue(900, T0));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0));

        _watch.Balance(new ReadingValue(5000, T0));
        Assert.Equal(Situation.JustPaid, _watch.Of(Flying, null, T0.AddMinutes(5)));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0.AddMinutes(5).AddSeconds(1)));
    }

    [Fact]
    public void ABalanceUnknownWhileTheStreamIsUp_IsKeptAcross_SoARiseAcrossItIsJustPaid()
    {
        _watch.Balance(new ReadingValue(1000, T0));
        _watch.Balance(null);
        _watch.Balance(new ReadingValue(5000, T0));

        Assert.Equal(Situation.JustPaid, _watch.Of(Flying, null, T0));
    }

    [Fact]
    public void TheStreamGoingDown_ForgetsTheBalance_SoTheFirstAfterIsNoCredit()
    {
        _watch.Balance(new ReadingValue(1000, T0));
        _watch.Balance(null);
        _watch.StreamDown();
        _watch.Balance(new ReadingValue(5000, T0));

        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0));
    }

    [Fact]
    public void TheFuel_IsLowOnceBelow10MinutesForTheCalloutsHold_UntilItRisesAbove15_OrHasNoReading()
    {
        _watch.Hydrogen(T0, 12);
        Assert.False(_watch.FuelLow(T0));

        _watch.Hydrogen(T0, 9.9);
        Assert.False(_watch.FuelLow(T0.AddSeconds(14)));
        Assert.Equal(Situation.FuelLow, _watch.Of(Flying, null, T0 + Callouts.Hold));

        // Latched between 10 and 15, and dropped above 15.
        _watch.Hydrogen(T0.AddSeconds(20), 15);
        Assert.True(_watch.FuelLow(T0.AddMinutes(5)));
        _watch.Hydrogen(T0.AddSeconds(30), 15.1);
        Assert.False(_watch.FuelLow(T0.AddSeconds(30)));

        _watch.Hydrogen(T0.AddSeconds(40), 4);
        _watch.Hydrogen(T0.AddMinutes(2), null);
        Assert.False(_watch.FuelLow(T0.AddMinutes(2)));
    }

    [Fact]
    public void AMomentBelow10Minutes_ShorterThanTheHold_IsNotLow()
    {
        _watch.Hydrogen(T0, 8);
        _watch.Hydrogen(T0.AddSeconds(5), 12);

        Assert.False(_watch.FuelLow(T0.AddMinutes(1)));
        Assert.Equal(Situation.InFlight, _watch.Of(Flying, null, T0.AddMinutes(1)));
    }

    [Fact]
    public void TheFuelLow_NeedsASeat()
    {
        _watch.Hydrogen(T0, 5);

        Assert.Equal(Situation.FuelLow, _watch.Of(Flying, null, T0.AddMinutes(1)));
        Assert.Equal(Situation.InPort, _watch.Of(OnFoot, GameSignals.Inside, T0.AddMinutes(1)));
    }

    [Fact]
    public void TheOrder_IsUnderFire_JustDied_FuelLow_JustPaid_ThenWhereThePlayerIs()
    {
        _watch.Balance(new ReadingValue(1000, T0));
        _watch.Balance(new ReadingValue(2000, T0));
        Assert.Equal(Situation.JustPaid, _watch.Of(LandedShip, null, T0));

        _watch.Hydrogen(T0 - Callouts.Hold, 5);
        Assert.Equal(Situation.FuelLow, _watch.Of(Flying, null, T0));

        _watch.Died(T0);
        Assert.Equal(Situation.JustDied, _watch.Of(Flying, null, T0));

        Lit("misl", T0);
        Assert.Equal(Situation.UnderFire, _watch.Of(Flying, null, T0));

        // Under fire needs a ship: on foot, the death is next.
        Assert.Equal(Situation.JustDied, _watch.Of(OnFoot, null, T0));
    }

    [Fact]
    public void OnlyTheSituationsFixedWords_CanLeave_WhateverTheShipHolds()
    {
        var marked = new ShipNow("MRKR_MARKERSHIP", Power: "MRKR_POWER", Landed: true, Warnings: [KeyValuePair.Create("shld", (string?)"major")], Hydrogen: 0.0123, Hull: 0.0456);
        Lit("hit", T0);

        var sentence = LlmAllowList.Situation(_watch.Of(marked, GameSignals.Inside, T0))!;

        Assert.Equal("Now: under fire.", sentence);
        Assert.DoesNotMatch("[0-9]", sentence);
        Assert.All(["MRKR", "MARKER", "shield", "inside"], marker => Assert.DoesNotContain(marker, sentence, StringComparison.OrdinalIgnoreCase));
    }

    private void Lit(string key, DateTimeOffset at) => _watch.Warning(key, new SignalValue("major", SignalSource.Telemetry, at));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
