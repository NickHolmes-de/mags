using Mags.App;
using Mags.Game.Telemetry.Decoding;
using Mags.GameState;
using Mags.Ledger;
using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>
/// The readings <c>now</c>'s views are written from, and the state note, against made-up readings of the game. The
/// ship's class is a marker past its maker's code, and the readings the views don't hold carry marker values, so that
/// only what the views name may be sent (DATA-17).
/// </summary>
public sealed class ReadingQueriesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(23.4, "23 minutes")]
    [InlineData(0.5, "under a minute")]
    [InlineData(1.2, "1 minute")]
    [InlineData(90.2, "90 minutes")]
    [InlineData(150, "2.5 hours")]
    public void Result_AReading_GivesTheTimeItLastsRoundedAsSpoken(double minutes, string lasts)
    {
        var result = ReadingQueries.Result(new HydrogenNow("DRAK_Cutlass_Black", Pilot: true, Landed: false, InTank: 0.404, MinutesLeft: minutes));

        Assert.Equal(("Cutlass Black", "40%", lasts, (string?)null), (result.Ship, result.InTank, result.Lasts, result.Note));
    }

    [Theory]
    [InlineData(null, true, false, 10.0, ReadingQueries.NoShipNote)]
    [InlineData("DRAK_Cutlass_Black", false, false, 10.0, ReadingQueries.NotPilotNote)]
    [InlineData("DRAK_Cutlass_Black", true, true, 10.0, ReadingQueries.LandedNote)]
    [InlineData("DRAK_Cutlass_Black", true, false, null, ReadingQueries.NoReadingNote)]
    public void Result_NoTimeToGive_SaysWhy(string? ship, bool pilot, bool landed, double? minutes, string note)
    {
        var result = ReadingQueries.Result(new HydrogenNow(ship, pilot, landed, 0.5, minutes));

        Assert.Equal(note, result.Note);
        Assert.Null(result.Lasts);
    }

    [Fact]
    public void Result_AShipsClass_IsItsNameWithoutItsMakersCode()
    {
        var result = ReadingQueries.Result(new HydrogenNow("MRKR_MARKERSHIP", true, false, 0.3, 12));

        Assert.Equal("12 minutes", result.Lasts);
        Assert.Equal("MARKERSHIP", result.Ship);
        Assert.DoesNotContain("MRKR", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StateNote_ADispatcherThatNeverRuns_IsCancelledWithTheExchange()
    {
        using var cancel = new CancellationTokenSource();
        var readings = new ReadingQueries(_ => { }, () => throw new InvalidOperationException(), () => null);

        var asked = readings.StateNoteAsync(cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
    }

    [Fact]
    public void PlayerStatus_FromTheLayer_GivesEachFieldRounded_WithItsBand_AndSendsNothingElse()
    {
        var layer = Layer();
        Publish(layer, GameReadings.Health, 0.823456);
        Publish(layer, GameReadings.Oxygen, 0.641234);
        Publish(layer, GameReadings.Hunger, 0.183456);
        Publish(layer, GameReadings.Thirst, 0.552345);
        Publish(layer, GameReadings.BodyTemperature, 36.93456);
        Publish(layer, GameReadings.HeartRate, 131.23456);
        Publish(layer, GameReadings.ExternalTemperature, -41.23456);
        Publish(layer, GameReadings.CrimeStat, 2);
        layer.Publish(GameSignals.Breathable, "no", SignalSource.Telemetry, T0);

        // Markers in what player_now does not hold.
        Publish(layer, GameReadings.Speed, 987654.321);
        Publish(layer, GameReadings.Balance, 876543.21);
        Publish(layer, GameReadings.HydrogenFuel, 0.765432);

        var result = ReadingQueries.Result(PlayerNow.From(layer, T0, T0.AddSeconds(1)));

        Assert.Equal(new StatusField("82%", null), result.Health);
        Assert.Equal(new StatusField("64%", null), result.Oxygen);
        Assert.Equal(new StatusField("18%", null), result.Food);
        Assert.Equal(new StatusField("55%", null), result.Drink);
        Assert.Equal(new StatusField("36.9 degrees", null), result.BodyTemperature);
        Assert.Equal(new StatusField("131 beats a minute", "high"), result.HeartRate);
        Assert.Equal(new StatusField(null, "no"), result.Breathable);
        Assert.Equal(new StatusField("-41 degrees", null), result.OutsideTemperature);
        Assert.Equal(new StatusField("2", null), result.CrimeStat);
        Assert.Null(result.Note);

        var text = result.ToString();
        Assert.All(["987", "876", "765", "3456", "2345", "1234"], marker => Assert.DoesNotContain(marker, text, StringComparison.Ordinal));
    }

    [Fact]
    public void PlayerStatus_ANormalHeartRate_IsNormal()
    {
        var layer = Layer();
        Publish(layer, GameReadings.HeartRate, 72);

        Assert.Equal(new StatusField("72 beats a minute", "normal"), ReadingQueries.Result(PlayerNow.From(layer, T0, T0)).HeartRate);
    }

    [Fact]
    public void PlayerStatus_AFieldTheLayerHoldsNoValueFor_IsUnknown()
    {
        var layer = Layer();
        Publish(layer, GameReadings.Health, 0.9);

        var result = ReadingQueries.Result(PlayerNow.From(layer, T0, T0));

        Assert.Equal(new StatusField("90%", null), result.Health);
        Assert.All(
            [result.Oxygen, result.Food, result.Drink, result.BodyTemperature, result.HeartRate, result.Breathable, result.OutsideTemperature, result.CrimeStat],
            field => Assert.Equal(StatusField.Unknown, field));
    }

    [Fact]
    public void PlayerStatus_ASignalNotShownByTelemetry_IsUnknown()
    {
        var layer = Layer();
        layer.Publish(GameSignals.Breathable, "yes", SignalSource.Assumed, T0);

        Assert.Equal(StatusField.Unknown, ReadingQueries.Result(PlayerNow.From(layer, T0, T0)).Breathable);
    }

    [Fact]
    public void PlayerStatus_NoFrameYet_OrNoneForTwoSeconds_IsNoStream_WithNoField()
    {
        var layer = Layer();
        Publish(layer, GameReadings.Health, 0.9);

        Assert.Null(PlayerNow.From(layer, lastFrame: null, T0));
        Assert.Null(PlayerNow.From(layer, T0, T0 + TelemetryFeed.StalledAfter + TimeSpan.FromMilliseconds(1)));
        Assert.NotNull(PlayerNow.From(layer, T0, T0 + TelemetryFeed.StalledAfter));

        Assert.Equal(new PlayerStatusResult(Note: StatusBands.NoStreamNote), ReadingQueries.Result((PlayerNow?)null));
    }

    [Fact]
    public void ShipStatus_FromTheLayer_GivesEachField_TheLightsLit_AndSendsNothingElse()
    {
        var layer = Layer();
        Telemetry(layer, GameSignals.Power, "on");
        Telemetry(layer, GameSignals.PowerShields, "off");
        Telemetry(layer, GameSignals.LandingGear, "deploying");
        Telemetry(layer, GameSignals.Vtol, "on");
        foreach (var key in GameSignals.WarningKeys)
        {
            Telemetry(layer, GameSignals.Warning(key), key switch { "shld" => "major", "cool" => "minor", "pwr" => "off", _ => "nominal" });
        }

        Publish(layer, GameReadings.Decoys, 12);
        Publish(layer, GameReadings.Noise, 4);
        Publish(layer, GameReadings.Hull, 0.873456);
        Publish(layer, GameReadings.Shields, 0.453456);

        // Markers in what ship_now and warnings_now do not hold.
        Publish(layer, GameReadings.Speed, 987654.321);
        Publish(layer, GameReadings.Balance, 876543.21);
        Publish(layer, GameReadings.HeartRate, 131.23456);
        layer.Publish(GameSignals.Lights, "on", SignalSource.Telemetry, T0);
        var trip = new TripNow("DRAK_Cutlass_Black", Pilot: false, "MRKR_STOP", "MRKR_TARGET", 0.412345, 0.765432, "MRKR_ZONE", Landed: true, "MRKR_START", HydrogenSeen: true, QuantumSeen: true);

        var result = ReadingQueries.Result(ShipNow.From(layer, trip, T0, T0.AddSeconds(1)));

        Assert.Equal("Cutlass Black", (string?)result.Ship);
        Assert.Equal(StatusField.State("on"), result.Power);
        Assert.Equal(StatusField.State("off"), result.ShieldPower);
        Assert.Equal(StatusField.State("moving"), result.Gear);
        Assert.Equal(StatusField.State("on"), result.Vtol);
        Assert.Equal(StatusField.State("yes"), result.Landed);
        Assert.Equal([new ShipWarning("shields", "major"), new ShipWarning("coolers", "minor")], result.Warnings);
        Assert.Equal("2", result.Count);
        Assert.Equal(new StatusField("41%", null), result.Hydrogen);
        Assert.Equal(new StatusField("77%", null), result.Quantum);
        Assert.Equal(new StatusField("12", null), result.Decoys);
        Assert.Equal(new StatusField("4", null), result.Noise);
        Assert.Equal(new StatusField("87%", null), result.Hull);
        Assert.Equal(new StatusField("45%", null), result.Shields);
        Assert.Null(result.Note);

        var text = result.ToString() + string.Join(" ", result.Warnings!);
        Assert.DoesNotContain("DRAK", text, StringComparison.Ordinal);
        Assert.All(["987", "876", "131", "3456", "2345", "STOP", "TARGET", "ZONE", "START", "lights", "Pilot", "shld", "cool "], marker => Assert.DoesNotContain(marker, text, StringComparison.Ordinal));
    }

    [Fact]
    public void ShipStatus_NoLightLit_IsAnEmptyListWithACountOfNought()
    {
        var layer = Layer();
        foreach (var key in GameSignals.WarningKeys)
        {
            Telemetry(layer, GameSignals.Warning(key), "nominal");
        }

        var result = ReadingQueries.Result(ShipNow.From(layer, Seated(), T0, T0));

        Assert.Empty(result.Warnings!);
        Assert.Equal("0", result.Count);
    }

    [Fact]
    public void ShipStatus_ALightNotRead_MakesTheCountUnknown_ButKeepsTheLightsLit()
    {
        var layer = Layer();
        foreach (var key in GameSignals.WarningKeys.Where(key => key != "radr"))
        {
            Telemetry(layer, GameSignals.Warning(key), key == "thr" ? "major" : "off");
        }

        var result = ReadingQueries.Result(ShipNow.From(layer, Seated(), T0, T0));

        Assert.Equal([new ShipWarning("thrusters", "major")], result.Warnings);
        Assert.Equal(StatusBands.Unknown, result.Count);
    }

    [Fact]
    public void ShipStatus_ASignalFromAssumedState_IsUnknown()
    {
        var layer = Layer();
        layer.Publish(GameSignals.LandingGear, "down", SignalSource.Assumed, T0);
        layer.Publish(GameSignals.Power, "on", SignalSource.Assumed, T0);
        layer.Publish(GameSignals.Warning("shld"), "major", SignalSource.Assumed, T0);

        var result = ReadingQueries.Result(ShipNow.From(layer, Seated(), T0, T0));

        Assert.Equal(StatusField.Unknown, result.Gear);
        Assert.Equal(StatusField.Unknown, result.Power);
        Assert.Empty(result.Warnings!);
        Assert.Equal(StatusBands.Unknown, result.Count);
    }

    [Fact]
    public void ShipStatus_AFieldNotKnown_IsUnknown_AFuelNotYetAboveNoughtIncluded()
    {
        var layer = Layer();
        var trip = Seated() with { Hydrogen = 0.5, HydrogenSeen = true, Quantum = 0, QuantumSeen = false };

        var result = ReadingQueries.Result(ShipNow.From(layer, trip, T0, T0));

        Assert.Equal(new StatusField("50%", null), result.Hydrogen);
        Assert.All(
            [result.Quantum, result.Power, result.ShieldPower, result.Gear, result.Vtol, result.Decoys, result.Noise, result.Hull, result.Shields],
            field => Assert.Equal(StatusField.Unknown, field));
        Assert.Equal(StatusField.State("no"), result.Landed);
    }

    [Fact]
    public void ShipStatus_OnFoot_IsNoShipSeated_AndNoStreamIsNoStream_WithNoField()
    {
        var layer = Layer();
        Telemetry(layer, GameSignals.Power, "on");

        Assert.Equal(new ShipStatusResult(Note: ReadingQueries.NoShipNote), ReadingQueries.Result(ShipNow.From(layer, Seated() with { Ship = null }, T0, T0)));

        Assert.Null(ShipNow.From(layer, Seated(), lastFrame: null, T0));
        Assert.Null(ShipNow.From(layer, Seated(), T0, T0 + TelemetryFeed.StalledAfter + TimeSpan.FromMilliseconds(1)));
        Assert.Equal(new ShipStatusResult(Note: StatusBands.NoStreamNote), ReadingQueries.Result((ShipNow?)null));
    }

    [Fact]
    public async Task StateNote_IsReadOnTheDispatcher_WhenAsked()
    {
        var posted = new List<Action>();
        var readings = new ReadingQueries(posted.Add, () => new PlayerNow(null, null, null, null, null, 131, null, null, null), () => null);

        var asked = readings.StateNoteAsync(TestContext.Current.CancellationToken);
        Assert.False(asked.IsCompleted);
        Assert.Single(posted)();

        var state = await asked;
        Assert.Equal([new StateNoteItem(StateNoteField.HeartRate, StateNoteBand.High)], state.Items);
        Assert.Null(state.Situation);
    }

    [Fact]
    public async Task StateNote_GivesTheSession_ReadBesideIt()
    {
        var posted = new List<Action>();
        var session = SessionEvents.None with { Died = true };
        var readings = new ReadingQueries(posted.Add, () => null, () => null, session: _ => Task.FromResult<SessionEvents?>(session));

        var asked = readings.StateNoteAsync(TestContext.Current.CancellationToken);
        Assert.Single(posted)();

        Assert.Same(session, (await asked).Session);
    }

    [Fact]
    public async Task StateNote_ASessionReadThatThrows_GivesNoSession_ButStillTheState()
    {
        var posted = new List<Action>();
        var readings = new ReadingQueries(posted.Add, () => null, () => new ShipNow(Ship: null), _ => Situation.OnFoot, _ => throw new InvalidOperationException("MARKER"));

        var asked = readings.StateNoteAsync(TestContext.Current.CancellationToken);
        Assert.Single(posted)();

        var state = await asked;
        Assert.Null(state.Session);
        Assert.Equal(Situation.OnFoot, state.Situation);
    }

    [Fact]
    public async Task StateNote_GivesTheSituation_ByTheSameRead_FromTheSameShip()
    {
        var posted = new List<Action>();
        var ship = new ShipNow("DRAK_Cutlass_Black", Landed: true);
        var reads = 0;
        ShipNow? seen = null;
        var readings = new ReadingQueries(
            posted.Add,
            () => null,
            () =>
            {
                reads++;
                return ship;
            },
            now =>
            {
                seen = now;
                return Situation.InPort;
            });

        var asked = readings.StateNoteAsync(TestContext.Current.CancellationToken);
        Assert.Single(posted)();

        Assert.Equal(Situation.InPort, (await asked).Situation);
        Assert.Same(ship, seen);
        Assert.Equal(1, reads);
    }

    [Fact]
    public void StateNote_FromTheLayer_GivesWhatIsOutOfItsBand_AndItsTextHoldsNoMarkerNorNumber()
    {
        var layer = Layer();
        Publish(layer, GameReadings.HeartRate, 131.23456);
        Publish(layer, GameReadings.Health, 0.123456);
        Publish(layer, GameReadings.Hunger, 0.023456);
        foreach (var key in GameSignals.WarningKeys)
        {
            Telemetry(layer, GameSignals.Warning(key), key switch { "qdrv" => "major", "cool" => "minor", "prox" or "hit" or "misl" => "major", _ => "nominal" });
        }

        // Markers in what the note does not send.
        Publish(layer, GameReadings.Speed, 987654.321);
        Publish(layer, GameReadings.ExternalTemperature, -273.15);
        Publish(layer, GameReadings.CrimeStat, 3);
        Telemetry(layer, GameSignals.Breathable, "no");
        Telemetry(layer, GameSignals.Power, "off");
        var trip = new TripNow("MRKR_MARKERSHIP", Pilot: true, "MRKR_STOP", "MRKR_TARGET", 0.012345, 0.023456, "MRKR_ZONE", Landed: false, "MRKR_START", HydrogenSeen: true, QuantumSeen: true);
        var now = T0.AddSeconds(1);

        var items = ReadingQueries.NoteItems(PlayerNow.From(layer, T0, now), ShipNow.From(layer, trip, T0, now));
        var note = LlmAllowList.StateNote(items)!;

        // The health and food have no threshold before #356, so they are left out; the heart rate's is set.
        Assert.Equal("Not well now: heart rate high, quantum drive warning (major), coolers warning (minor).", note);
        Assert.DoesNotMatch("[0-9]", note);
        Assert.All(["MRKR", "MARKERSHIP", "STOP", "proximity", "hit", "missile", "breath", "crime", "power"], marker => Assert.DoesNotContain(marker, note, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void StateNote_AllWell_IsEmpty()
    {
        var layer = Layer();
        Publish(layer, GameReadings.HeartRate, 78);
        foreach (var key in GameSignals.WarningKeys)
        {
            Telemetry(layer, GameSignals.Warning(key), "nominal");
        }

        Assert.Empty(ReadingQueries.NoteItems(PlayerNow.From(layer, T0, T0), ShipNow.From(layer, Seated(), T0, T0)));
    }

    [Fact]
    public void StateNote_LeavesOutEachKindOfUnknown()
    {
        var layer = Layer();
        Publish(layer, GameReadings.HeartRate, 131);
        layer.Publish(GameSignals.Warning("shld"), "major", SignalSource.Assumed, T0);

        // No stream: nothing at all.
        Assert.Empty(ReadingQueries.NoteItems(PlayerNow.From(layer, lastFrame: null, T0), ShipNow.From(layer, Seated(), lastFrame: null, T0)));
        Assert.Empty(ReadingQueries.NoteItems(null, null));

        // A warning not shown by telemetry is unknown, and a field the layer holds no value for is too: neither is noted.
        Assert.Equal(
            [new StateNoteItem(StateNoteField.HeartRate, StateNoteBand.High)],
            ReadingQueries.NoteItems(PlayerNow.From(layer, T0, T0), ShipNow.From(layer, Seated(), T0, T0)));

        // No ship seated: nothing of the ship, though a light is lit.
        Telemetry(layer, GameSignals.Warning("shld"), "major");
        Assert.Equal(
            [new StateNoteItem(StateNoteField.HeartRate, StateNoteBand.High)],
            ReadingQueries.NoteItems(PlayerNow.From(layer, T0, T0), ShipNow.From(layer, Seated() with { Ship = null }, T0, T0)));
        Assert.Contains(
            new StateNoteItem(StateNoteField.ShieldsWarning, StateNoteBand.Major),
            ReadingQueries.NoteItems(PlayerNow.From(layer, T0, T0), ShipNow.From(layer, Seated(), T0, T0)));
    }

    [Fact]
    public void EveryWarningLight_HasItsWord() =>
        Assert.All(GameSignals.WarningKeys, key => Assert.True(StatusBands.WarningWords.ContainsKey(key), key));

    private static TripNow Seated() => new("DRAK_Cutlass_Black", Pilot: true, Stop: null, Target: null, Hydrogen: null, Quantum: null);

    private static void Telemetry(GameStateLayer layer, string id, string state) => layer.Publish(id, state, SignalSource.Telemetry, T0);

    private static GameStateLayer Layer() =>
        new(GameSignals.All, new AppLog(new StringWriter(), TimeProvider.System, profile: null), GameReadings.All);

    private static void Publish(GameStateLayer layer, string id, double value) => layer.PublishReading(id, value, T0);
}
