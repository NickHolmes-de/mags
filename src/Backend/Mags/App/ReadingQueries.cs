using Mags.Game.Telemetry.Decoding;
using Mags.GameState;
using Mags.Ledger;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>What the dispatcher knows of the hydrogen now: the ship, the seat, the tank and the minutes left at this burn.</summary>
/// <param name="Ship">The ship's class while the player sits in it; null with none.</param>
/// <param name="MinutesLeft">The minutes of hydrogen left at the current burn; null with no reading.</param>
internal sealed record HydrogenNow(string? Ship, bool Pilot, bool Landed, double? InTank, double? MinutesLeft);

/// <summary>
/// The player's character as the game-state layer holds it now, unrounded, each value null when the layer holds none
/// or, for a signal, when telemetry did not show it.
/// </summary>
/// <param name="Hunger">The game's <c>hunger</c>, a fraction that falls as the character goes hungry.</param>
/// <param name="Thirst">The game's <c>thirst</c>, a fraction that falls as the character goes thirsty.</param>
/// <param name="Breathable"><c>yes</c> or <c>no</c>, as telemetry shows it.</param>
internal sealed record PlayerNow(
    double? Health,
    double? Oxygen,
    double? Hunger,
    double? Thirst,
    double? BodyTemperature,
    double? HeartRate,
    string? Breathable,
    double? OutsideTemperature,
    double? CrimeStat)
{
    /// <summary>
    /// The player's state from <paramref name="layer"/>, read on the dispatcher; null with no stream: no frame yet, or
    /// none for <see cref="TelemetryFeed.StalledAfter"/>, since the layer holds a value unchanged through a stall.
    /// </summary>
    /// <param name="lastFrame">The time of the feed's last frame, <see cref="TelemetryFeed.LastFrame"/>.</param>
    public static PlayerNow? From(GameStateLayer layer, DateTimeOffset? lastFrame, DateTimeOffset now)
    {
        if (lastFrame is not { } last || now - last > TelemetryFeed.StalledAfter)
        {
            return null;
        }

        double? Read(string id) => layer.Read(id)?.Number;

        // A signal counts only when telemetry shows it, so that a guess is never said as the state.
        var breathable = layer.Value(GameSignals.Breathable) is { Source: SignalSource.Telemetry } shown ? shown.State : null;
        return new PlayerNow(
            Read(GameReadings.Health),
            Read(GameReadings.Oxygen),
            Read(GameReadings.Hunger),
            Read(GameReadings.Thirst),
            Read(GameReadings.BodyTemperature),
            Read(GameReadings.HeartRate),
            breathable,
            Read(GameReadings.ExternalTemperature),
            Read(GameReadings.CrimeStat));
    }
}

/// <summary>
/// The ship the player sits in as the game-state layer and <c>CurrentTrip</c> hold it now, unrounded, each value null
/// when it is not known: the layer holds none, a signal's shown value is not telemetry's, or a fuel has not been above 0
/// since the player sat down.
/// </summary>
/// <param name="Ship">The ship's class, <c>CurrentTrip</c>'s; null with no ship seated, and then nothing else is read.</param>
/// <param name="Gear"><c>down</c>, <c>up</c> or a moving state, <c>deploying</c> or <c>retracting</c>.</param>
/// <param name="Vtol"><c>on</c>, <c>off</c> or a moving state.</param>
/// <param name="Warnings">Each warning light's key with its state, in the stream's order; the state null when not known.</param>
internal sealed record ShipNow(
    string? Ship,
    string? Power = null,
    string? ShieldPower = null,
    string? Gear = null,
    string? Vtol = null,
    bool Landed = false,
    IReadOnlyList<KeyValuePair<string, string?>>? Warnings = null,
    double? Hydrogen = null,
    double? Quantum = null,
    double? Decoys = null,
    double? Noise = null,
    double? Hull = null,
    double? Shields = null)
{
    /// <summary>
    /// The ship from <paramref name="layer"/> and <paramref name="trip"/>, read on the dispatcher; null with no stream,
    /// as <see cref="PlayerNow.From"/>.
    /// </summary>
    public static ShipNow? From(GameStateLayer layer, TripNow trip, DateTimeOffset? lastFrame, DateTimeOffset now)
    {
        if (lastFrame is not { } last || now - last > TelemetryFeed.StalledAfter)
        {
            return null;
        }

        if (trip.Ship is not { } ship)
        {
            return new ShipNow(Ship: null);
        }

        double? Read(string id) => layer.Read(id)?.Number;

        // A signal counts only when telemetry shows it, so that what the actions sent imply is never said as the state.
        string? Shown(string id) => layer.Value(id) is { Source: SignalSource.Telemetry } shown ? shown.State : null;

        return new ShipNow(
            ship,
            Shown(GameSignals.Power),
            Shown(GameSignals.PowerShields),
            Shown(GameSignals.LandingGear),
            Shown(GameSignals.Vtol),
            trip.Landed,
            [.. GameSignals.WarningKeys.Select(key => KeyValuePair.Create(key, Shown(GameSignals.Warning(key))))],
            trip.HydrogenSeen ? trip.Hydrogen : null,
            trip.QuantumSeen ? trip.Quantum : null,
            Read(GameReadings.Decoys),
            Read(GameReadings.Noise),
            Read(GameReadings.Hull),
            Read(GameReadings.Shields));
    }
}

/// <summary>
/// The game's readings as an exchange and <c>now</c>'s views read them (docs/voice-llm-briefing.md "The State Note",
/// docs/voice-llm-readings.md "The Game's Readings as Views"). The player's and the ship's state are the game-state
/// layer's, on the dispatcher, so the state note is posted there and its answer awaited, so that it is read at the
/// moment asked. The <c>Result</c> methods band each field by <see cref="StatusBands"/>' one table, as <see
/// cref="NowAdapter"/> writes <c>player_now</c>, <c>ship_now</c> and <c>warnings_now</c> from them, so that the note
/// and the views never disagree.
/// </summary>
/// <param name="post">Posts an item to the dispatcher.</param>
/// <param name="player">Reads the player's state now, null with no stream; called on the dispatcher.</param>
/// <param name="ship">Reads the ship's state now, null with no stream; called on the dispatcher.</param>
/// <param name="situation">
/// Works the situation out from the ship just read, null with no stream (<see cref="SituationWatch.Of"/>); called on the
/// dispatcher. None when not given.
/// </param>
/// <param name="session">
/// Reads what has happened this session (<see cref="SessionNow.ReadAsync"/>), beside the dispatcher's read; none when not
/// given. One that fails gives none, and the note and the situation still come.
/// </param>
internal sealed class ReadingQueries(
    Action<Action> post,
    Func<PlayerNow?> player,
    Func<ShipNow?> ship,
    Func<ShipNow?, Situation?>? situation = null,
    Func<CancellationToken, Task<SessionEvents?>>? session = null) : IGameReadings
{
    /// <summary>The note with no ship seated: <c>trip_fuel</c>'s reason, so that the two never word it apart.</summary>
    public const string NoShipNote = NowAdapter.NoShipNote;
    public const string NotPilotNote = "not flying as pilot";
    public const string LandedNote = "landed";
    public const string NoReadingNote = "no reading at this burn";

    /// <summary>
    /// The note's items and the situation, by one read on the dispatcher, from one reading of the ship; and what has
    /// happened this session, read at once beside it.
    /// </summary>
    public async Task<StateNow> StateNoteAsync(CancellationToken cancellation)
    {
        var events = SessionAsync(cancellation);
        var state = await OnDispatcherAsync(
            () =>
            {
                var shipNow = ship();
                return new StateNow(NoteItems(player(), shipNow), situation?.Invoke(shipNow));
            },
            cancellation).ConfigureAwait(false);
        return state with { Session = await events.ConfigureAwait(false) };
    }

    /// <summary>What has happened this session; none when not given, or when its read throws, so that the state still comes.</summary>
    private async Task<SessionEvents?> SessionAsync(CancellationToken cancellation)
    {
        if (session is null)
        {
            return null;
        }

        try
        {
            return await session(cancellation).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// What is out of its normal band in <paramref name="player"/> and <paramref name="ship"/>, by the bands' one table
    /// (<see cref="StatusBands"/>): nothing with no stream, nothing of the ship with none seated, nothing of a field the
    /// layer holds no value for or whose threshold is not yet set, and only the warning lights the note names, lit.
    /// </summary>
    internal static IReadOnlyList<StateNoteItem> NoteItems(PlayerNow? player, ShipNow? ship)
    {
        var items = new List<StateNoteItem>();
        if (player is not null)
        {
            AddBand(items, StateNoteField.Health, player.Health, StatusBands.Health);
            AddBand(items, StateNoteField.Oxygen, player.Oxygen, StatusBands.Oxygen);
            AddBand(items, StateNoteField.BodyTemperature, player.BodyTemperature, StatusBands.BodyTemperature);
            AddBand(items, StateNoteField.HeartRate, player.HeartRate, StatusBands.HeartRate);
            AddBand(items, StateNoteField.Food, player.Hunger, StatusBands.Food);
            AddBand(items, StateNoteField.Drink, player.Thirst, StatusBands.Drink);
        }

        if (ship is { Ship: not null })
        {
            AddBand(items, StateNoteField.Hull, ship.Hull, StatusBands.Hull);
            AddBand(items, StateNoteField.Shields, ship.Shields, StatusBands.Shields);
            foreach (var (key, state) in ship.Warnings ?? [])
            {
                if (StateNoteTable.Warnings.TryGetValue(key, out var field) && state is "minor" or "major")
                {
                    items.Add(new(field, state == "major" ? StateNoteBand.Major : StateNoteBand.Minor));
                }
            }
        }

        return items;
    }

    /// <summary>Adds <paramref name="field"/> when its reading is known and out of its normal band.</summary>
    private static void AddBand(List<StateNoteItem> items, StateNoteField field, double? value, FieldBands bands)
    {
        StateNoteBand? noted = (value is { } read ? bands.Of(read) : null) switch
        {
            "low" => StateNoteBand.Low,
            "cold" => StateNoteBand.Cold,
            "hot" => StateNoteBand.Hot,
            "high" => StateNoteBand.High,
            _ => null,
        };
        if (noted is { } band)
        {
            items.Add(new(field, band));
        }
    }

    /// <summary>The result for <paramref name="now"/>: the time it lasts, or the note that says why there is none.</summary>
    internal static EnduranceResult Result(HydrogenNow now)
    {
        if (now.Ship is not { } ship)
        {
            return new EnduranceResult(null, null, null, NoShipNote);
        }

        var name = GameName.OfShip(ship);
        var inTank = now.InTank is { } fraction ? Figures.Share(fraction) : null;
        var note = !now.Pilot ? NotPilotNote
            : now.Landed ? LandedNote
            : now.MinutesLeft is null ? NoReadingNote
            : null;
        return new EnduranceResult(name, inTank, note is null ? Figures.Duration(now.MinutesLeft!.Value) : null, note);
    }

    /// <summary>
    /// The result for <paramref name="now"/>: each field rounded by <see cref="Figures"/> and banded by
    /// <see cref="StatusBands"/>, <c>unknown</c> where the layer holds no value; or the note "no stream".
    /// </summary>
    internal static PlayerStatusResult Result(PlayerNow? now) => now is null
        ? new PlayerStatusResult(Note: StatusBands.NoStreamNote)
        : new PlayerStatusResult(
            Health: StatusField.Of(now.Health, Figures.Share, StatusBands.Health),
            Oxygen: StatusField.Of(now.Oxygen, Figures.Share, StatusBands.Oxygen),
            Food: StatusField.Of(now.Hunger, Figures.Share, StatusBands.Food),
            Drink: StatusField.Of(now.Thirst, Figures.Share, StatusBands.Drink),
            BodyTemperature: StatusField.Of(now.BodyTemperature, c => Figures.Degrees(c, 1), StatusBands.BodyTemperature),
            HeartRate: StatusField.Of(now.HeartRate, Figures.BeatsPerMinute, StatusBands.HeartRate),
            Breathable: StatusField.State(now.Breathable),
            OutsideTemperature: StatusField.Of(now.OutsideTemperature, c => Figures.Degrees(c, 0)),
            CrimeStat: StatusField.Of(now.CrimeStat, Whole));

    /// <summary>
    /// The result for <paramref name="now"/>: the ship, each state as its band, each figure rounded by
    /// <see cref="Figures"/>, and the warnings lit by their word with their count; <c>unknown</c> where a value is not
    /// known; or the note "no stream" or "no ship seated".
    /// </summary>
    internal static ShipStatusResult Result(ShipNow? now)
    {
        if (now is null)
        {
            return new ShipStatusResult(Note: StatusBands.NoStreamNote);
        }

        if (now.Ship is not { } ship)
        {
            return new ShipStatusResult(Note: NoShipNote);
        }

        var warnings = now.Warnings ?? [];
        var lit = warnings
            .Where(warning => warning.Value is { } state && StatusBands.IsLit(state))
            .Select(warning => new ShipWarning(StatusBands.WarningWords[warning.Key], warning.Value!))
            .ToList();
        var count = warnings.Count == 0 || warnings.Any(warning => warning.Value is null) ? StatusBands.Unknown : Figures.Count(lit.Count);
        return new ShipStatusResult(
            Ship: GameName.OfShip(ship),
            Power: StatusField.State(now.Power),
            ShieldPower: StatusField.State(now.ShieldPower),
            Gear: StatusField.State(Moving(now.Gear)),
            Vtol: StatusField.State(Moving(now.Vtol)),
            Landed: StatusField.State(now.Landed ? "yes" : "no"),
            Warnings: lit,
            Count: count,
            Hydrogen: StatusField.Of(now.Hydrogen, Figures.Share),
            Quantum: StatusField.Of(now.Quantum, Figures.Share),
            Decoys: StatusField.Of(now.Decoys, Whole),
            Noise: StatusField.Of(now.Noise, Whole),
            Hull: StatusField.Of(now.Hull, Figures.Share, StatusBands.Hull),
            Shields: StatusField.Of(now.Shields, Figures.Share, StatusBands.Shields));
    }

    /// <summary>A gear's or VTOL's state, a moving state as <c>moving</c>, since the player asks where it is, not which way it goes.</summary>
    private static string? Moving(string? state) => state is "deploying" or "retracting" ? "moving" : state;

    /// <summary>A count or a level, as a whole number.</summary>
    private static string Whole(double value) => Figures.Count((long)Math.Round(value, MidpointRounding.AwayFromZero));

    /// <summary>Runs <paramref name="work"/> on the dispatcher and awaits its answer, or the end of the exchange.</summary>
    private async Task<T> OnDispatcherAsync<T>(Func<T> work, CancellationToken cancellation)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                answer.TrySetResult(work());
            }
            catch (Exception e)
            {
                answer.TrySetException(e);
            }
        });
        return await answer.Task.WaitAsync(cancellation).ConfigureAwait(false);
    }
}
