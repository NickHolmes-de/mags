using Mags.GameState;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class CalloutsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private readonly Callouts _callouts = new();

    public CalloutsTests() => _callouts.Take(new FlightState(T0, Pilot: true, Landed: false, InUniverse: true));

    [Fact]
    public void Hydrogen_BelowTenMinutesForFifteenSeconds_CallsTen()
    {
        Assert.Empty(_callouts.Take(new HydrogenMinutes(T0, 9.5)));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(14))));

        Assert.Equal(["hydrogen_ten_minutes"], _callouts.Take(new CalloutTick(T0.AddSeconds(15))));
        Assert.True(_callouts.StillDue("hydrogen_ten_minutes"));
    }

    [Fact]
    public void Hydrogen_ABurstThatComesBackWithinFifteenSeconds_CallsNothing()
    {
        _callouts.Take(new HydrogenMinutes(T0, 9.5));
        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(10), 12));

        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(30))));
    }

    [Fact]
    public void Hydrogen_EachThresholdPlaysOnce_UntilTheMinutesRiseAboveOneAndAHalfTimesIt()
    {
        _callouts.Take(new HydrogenMinutes(T0, 9));
        Assert.Single(_callouts.Take(new CalloutTick(T0.AddSeconds(15))));

        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(60), 14));
        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(61), 9));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(80))));

        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(100), 16));
        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(101), 9));
        Assert.Equal(["hydrogen_ten_minutes"], _callouts.Take(new CalloutTick(T0.AddSeconds(120))));
    }

    [Fact]
    public void Hydrogen_ARefillOrALanding_ResetsTheRepeat()
    {
        _callouts.Take(new HydrogenMinutes(T0, 9));
        Assert.Single(_callouts.Take(new CalloutTick(T0.AddSeconds(15))));

        _callouts.Take(new Refilled(T0.AddSeconds(50)));
        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(50), 9));
        Assert.Equal(["hydrogen_ten_minutes"], _callouts.Take(new CalloutTick(T0.AddSeconds(65))));
    }

    [Fact]
    public void Hydrogen_SeveralThresholdsAtOnce_CallsTheMostUrgent()
    {
        _callouts.Take(new HydrogenMinutes(T0, 1.5));

        Assert.Equal(["hydrogen_two_minutes"], _callouts.Take(new CalloutTick(T0.AddSeconds(15))));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(60))));
    }

    [Fact]
    public void Hydrogen_OnlyWhileFlyingAsThePilot()
    {
        _callouts.Take(new FlightState(T0, Pilot: true, Landed: true, InUniverse: true));
        _callouts.Take(new HydrogenMinutes(T0, 9));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(20))));

        _callouts.Take(new FlightState(T0.AddSeconds(30), Pilot: false, Landed: false, InUniverse: true));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(60))));
        Assert.False(_callouts.StillDue("hydrogen_ten_minutes"));
    }

    [Fact]
    public void TwoCalloutsDue_PlayAtLeastThirtySecondsApart()
    {
        _callouts.Take(new HydrogenMinutes(T0, 9));
        Assert.Single(_callouts.Take(new CalloutTick(T0.AddSeconds(15))));

        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(20), 4));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(35))));
        Assert.Equal(["hydrogen_five_minutes"], _callouts.Take(new CalloutTick(T0.AddSeconds(45))));
    }

    [Fact]
    public void ACalloutThatWaitedThirtySeconds_IsDropped()
    {
        _callouts.Take(new HydrogenMinutes(T0, 9));
        Assert.Single(_callouts.Take(new CalloutTick(T0.AddSeconds(15))));
        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(16), 4));
        _callouts.Take(new CalloutTick(T0.AddSeconds(31)));

        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(70))));
    }

    [Fact]
    public void MutedOrSwitchedOff_NothingPlays_AndNothingStaleAfter()
    {
        _callouts.Muted = true;
        _callouts.Take(new HydrogenMinutes(T0, 9));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(20))));

        _callouts.Muted = false;
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(25))));

        _callouts.Enabled = false;
        _callouts.Take(new HydrogenMinutes(T0.AddSeconds(30), 4));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(60))));
    }

    [Theory]
    [InlineData(-0.05, -0.10, "hydrogen_not_enough")]
    [InlineData(0.02, -0.03, "hydrogen_tight")]
    public void Trip_AUsualLegThatRunsDryOrOnlyTheWorst_CallsNotEnoughOrTight(double afterMedian, double afterMost, string clip)
    {
        Assert.Equal([clip], _callouts.Take(Trip(T0, "Lorville", afterMedian, afterMost)));
        Assert.True(_callouts.StillDue(clip));
    }

    [Fact]
    public void Trip_FuelLeftAfterBoth_CallsNothing() =>
        Assert.Empty(_callouts.Take(Trip(T0, "Lorville", 0.20, 0.05)));

    [Fact]
    public void Trip_TheQuantumFuel_CallsTheSameWay_AfterTheGap()
    {
        var trip = new TripFuel(T0, "Lorville", [new(FuelKind.Hydrogen, 3, 0.4, 0.5, -0.1, -0.2), new(FuelKind.Quantum, 3, 0.2, 0.4, 0.1, -0.1)]);

        Assert.Equal(["hydrogen_not_enough"], _callouts.Take(trip));
        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(10))));
        Assert.Equal(["quantum_tight"], _callouts.Take(new CalloutTick(T0.AddSeconds(30))));
    }

    [Fact]
    public void Trip_TheSameDestinationAgain_CallsOnlyTenMinutesLaterOrAfterARefill()
    {
        Assert.Single(_callouts.Take(Trip(T0, "Lorville", -0.1, -0.2)));
        Assert.Empty(_callouts.Take(Trip(T0.AddMinutes(5), "Lorville", -0.1, -0.2)));
        Assert.Single(_callouts.Take(Trip(T0.AddMinutes(10), "Lorville", -0.1, -0.2)));

        _callouts.Take(new Refilled(T0.AddMinutes(11)));
        Assert.Single(_callouts.Take(Trip(T0.AddMinutes(12), "Lorville", -0.1, -0.2)));
    }

    [Fact]
    public void Trip_AnotherDestination_CallsAtOnce_AndARefillDropsTheOneWaiting()
    {
        Assert.Single(_callouts.Take(Trip(T0, "Lorville", -0.1, -0.2)));
        Assert.Empty(_callouts.Take(Trip(T0.AddSeconds(10), "Everus Harbor", -0.1, -0.2)));

        _callouts.Take(new Refilled(T0.AddSeconds(20)));

        Assert.Empty(_callouts.Take(new CalloutTick(T0.AddSeconds(35))));
        Assert.False(_callouts.StillDue("hydrogen_not_enough"));
    }

    [Fact]
    public void Trip_NotAsThePilot_CallsNothing()
    {
        _callouts.Take(new FlightState(T0, Pilot: false, Landed: true, InUniverse: true));

        Assert.Empty(_callouts.Take(Trip(T0, "Lorville", -0.1, -0.2)));
    }

    [Fact]
    public void Trip_Muted_CountsAsPlayed()
    {
        _callouts.Muted = true;
        Assert.Empty(_callouts.Take(Trip(T0, "Lorville", -0.1, -0.2)));

        _callouts.Muted = false;
        Assert.Empty(_callouts.Take(Trip(T0.AddMinutes(1), "Lorville", -0.1, -0.2)));
    }

    [Fact]
    public void TripLines_OfEveryKind_AreInTheTable() =>
        Assert.All(FuelKinds.All.Select(Callouts.TripLines).SelectMany(c => new[] { c.NotEnough, c.Tight }), clip => Assert.Contains(FixedLines.All, c => c.Name == clip));

    [Fact]
    public void TripLines_TheQuantumFuel_HasItsOwn() =>
        Assert.Equal((FixedLines.QuantumNotEnough, FixedLines.QuantumTight), Callouts.TripLines(FuelKind.Quantum));

    private static TripFuel Trip(DateTimeOffset time, string destination, double afterMedian, double afterMost) =>
        new(time, destination, [new(FuelKind.Hydrogen, 3, 0.3, 0.4, afterMedian, afterMost)]);
}
