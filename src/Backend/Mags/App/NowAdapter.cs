using Mags.GameState;
using Mags.Ledger;
using Mags.Places;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// Maps what the game shows now into the store's <c>now</c> table (docs/crew-member-store.md "The Tables"): where the player is, the ship and whether
/// they pilot it, its fuels as shares, the quantum target and whether it has landed, from <see cref="CurrentTrip"/>, the
/// one owner of the seat, the ship and the landing (docs/app-wiring.md "The Wiring"), whose fuels are the game-state layer's as
/// the recorder takes them; and the player's and the ship's readings, the vitals among them, which leave only in a
/// query's result of their views, rounded and banded (DATA-23).
/// </summary>
internal static class NowAdapter
{
    /// <param name="trip">What the game shows now.</param>
    /// <param name="places">The store of places, which finds where the player is; null for none, and then the raw names.</param>
    /// <param name="records">The ledger's records, which the trip's fuel is worked out from; null or none for no ledger.</param>
    /// <param name="readings">The player's and the ship's readings; null for none read, and then none of their rows.</param>
    /// <param name="chartsDated">
    /// Whether the store of places is from another build than the game's (<see cref="PlacesStatus.ChartsDated"/>), so that an answer about
    /// a place says the charts may be out of date (docs/locations.md "The Store").
    /// </param>
    /// <param name="contracts">The contracts held in this run of the game (<see cref="ContractsNow"/>); null for none.</param>
    /// <param name="factions">The universe's files' factions of contracts (docs/ledger-runs.md "A Contract's Faction"); null for none.</param>
    /// <param name="time">The moment the minutes since a contract was taken, and since the log's moments, are told to; needed only with them.</param>
    /// <param name="commands">Every fixed phrase with whether its action has a key now (<see cref="PhraseList.Now"/>); null for none.</param>
    /// <returns>
    /// The state's one row, or none when nothing is known: no place, no ship, no target, no jurisdiction and charts not
    /// dated, as while the game is not running; the trip's fuel, a row for each fuel with a leg of the route, or one row
    /// of the reason there is none; the player's and the ship's readings, each one row or none
    /// (<see cref="Readings"/>); a row for each contract held (<see cref="Contracts"/>); and a row for each fixed phrase
    /// (<see cref="Commands"/>).
    /// </returns>
    public static StoreRows Rows(
        TripNow trip,
        PlaceIndex? places,
        IReadOnlyList<LedgerRecord>? records = null,
        NowReadings? readings = null,
        bool chartsDated = false,
        HeldContracts? contracts = null,
        ContractFactions? factions = null,
        DateTimeOffset time = default,
        CommandKeys? commands = null)
    {
        ArgumentNullException.ThrowIfNull(trip);
        var rows = new StoreRows(StoreTables.Now);
        foreach (var row in TripFuel(trip, places, records ?? []))
        {
            rows.Add(StoreTables.TripFuel, row);
        }

        Readings(rows, readings, time);
        Contracts(rows, contracts, factions ?? ContractFactions.None, time);
        Commands(rows, commands);
        return State(rows, trip, places, chartsDated);
    }

    /// <summary>
    /// Each fixed phrase, in the phrase table's order: the phrase, the category and name the key-bindings screen shows
    /// its action under, cleaned, null for an action not in the bindings table, whether it has a key, and which bindings
    /// that was worked out from, the player's while the game runs and the defaults while it does not.
    /// </summary>
    private static void Commands(StoreRows rows, CommandKeys? commands)
    {
        if (commands is null)
        {
            return;
        }

        var bindings = commands.Players ? StoreTables.PlayerBindings : StoreTables.DefaultBindings;
        foreach (var key in commands.Keys)
        {
            rows.Add(StoreTables.Commands, key.Phrase.Phrase, key.Category, key.ActionName, key.Bound ? StoreTables.Yes : StoreTables.No, bindings);
        }
    }

    /// <summary>
    /// Each contract held, oldest taken first: its faction, from the universe's store of the game's channel first, else the
    /// giver its definition names (docs/ledger-runs.md "A Contract's Faction"; <see cref="ContractsNow"/> holds no issuer, so where a run's entries name
    /// one, <c>open_runs</c> may give it and this the giver), else "faction unknown" as history has it; its
    /// difficulty's fixed word, null for none; and the minutes since it was taken, never below 0. Never its ID or its
    /// definition (docs/crew-member-query.md "The Views").
    /// </summary>
    private static void Contracts(StoreRows rows, HeldContracts? contracts, ContractFactions factions, DateTimeOffset time)
    {
        foreach (var held in contracts?.Contracts ?? [])
        {
            var faction = factions.Of(contracts!.Channel, held.DefinitionId, held.Definition)
                ?? ContractDefinition.Giver(held.Definition)
                ?? LedgerMeasures.FactionUnknown;
            rows.Add(StoreTables.ContractsHeld, faction, ContractDefinition.Difficulty(held.Definition), Math.Max((time - held.Taken).TotalMinutes, 0));
        }
    }

    /// <summary><c>trip_fuel</c>'s reason with no ship seated, from a fixed set in the code.</summary>
    public const string NoShipNote = "no ship seated";

    /// <summary><c>trip_fuel</c>'s reason with no quantum target set.</summary>
    public const string NoTargetNote = "no quantum target set";

    /// <summary><c>trip_fuel</c>'s reason when the stop the ship is at has no name.</summary>
    public const string NoStopNote = "the stop the ship is at has no name";

    /// <summary><c>trip_fuel</c>'s reason when no leg of the route was flown in this ship.</summary>
    public const string NoRouteLegNote = "no leg of this route in this ship";

    /// <summary><c>trip_fuel</c>'s reason on a fuel's row when fewer of its legs were flown than a usual figure needs.</summary>
    public const string FewLegsNote = "fewer than three legs";

    /// <summary>
    /// The fuel for the trip from where the player is to the quantum target (docs/ledger-measures.md "The Fuel a Leg Usually
    /// Takes"): for each fuel with a leg of the route in this ship, a row of the ship, the stop it is at (a jump's, else
    /// the route's start), the target and the fuel, with whether it is enough, the legs, the usual and the most, what is
    /// in the tank and, after each, what would be left or what the tank would be short by; or one row of only the stops
    /// known and the reason there is none. No figure is below 0 (docs/voice-llm-readings.md "A Reading Whose Sign Matters").
    /// </summary>
    private static object?[][] TripFuel(TripNow trip, PlaceIndex? places, IReadOnlyList<LedgerRecord> records)
    {
        static object?[][] None(string? ship, string? from, string? to, string reason) =>
            [[ship, from, to, null, reason, null, null, null, null, null, null, null, null, null]];

        if (trip.Ship is not { } shipClass)
        {
            return None(null, null, null, NoShipNote);
        }

        var ship = HistoryAdapter.ShipName(shipClass);
        var stopName = StopNames.Through(() => places);
        var stop = trip.Stop ?? trip.Start;
        var from = stop is null ? null : stopName(stop);
        var to = trip.Target is null ? null : stopName(trip.Target);
        if (trip.Target is null)
        {
            return None(ship, from, null, NoTargetNote);
        }

        if (stop is null)
        {
            return None(ship, null, to, NoStopNote);
        }

        // The route is matched on the stops' keys, as the routes are (docs/ledger-legs.md "Routes").
        var usual = LedgerLegs.Usual(
            records, shipClass, stop, trip.Target, trip.Hydrogen, trip.Quantum,
            StopNames.KeysThrough(() => places), StopNames.StartsThrough(() => places)) ?? [];
        if (usual.Count == 0)
        {
            return None(ship, from, to, NoRouteLegNote);
        }

        return [.. usual.Select(u =>
        {
            // What would be left is worked out from the usual and the most as given, never below 0, so that a row never
            // reads more left than is in the tank; a rise only adds, so whether the tank runs dry is the ledger's sign.
            var inTank = u.Kind == FuelKind.Hydrogen ? trip.Hydrogen : trip.Quantum;
            var (median, most) = (HistoryAdapter.Used(u.Median), HistoryAdapter.Used(u.Most));
            var (afterMedian, afterMost) = (inTank - median, inTank - most);
            return new object?[]
            {
                ship, from, to, u.Kind.Name, u.Median is null ? FewLegsNote : null, Enough(afterMedian, afterMost),
                (long)u.Used.Count, median, most, inTank,
                Left(afterMedian), Left(afterMost), Short(afterMedian), Short(afterMost),
            };
        })];
    }

    /// <summary>The least shortfall given, so that a tank that runs dry is never short by 0%.</summary>
    private const double LeastShort = 0.01;

    /// <summary>
    /// Whether the fuel lasts, from the unrounded figures, with a usual as the callouts' trip check has it
    /// (docs/voice-callouts.md "Fuel for the Trip"): <c>no</c> when a usual leg would run the tank dry, <c>tight</c> when
    /// only the leg that used the most would, and <c>yes</c> when the tank would still hold fuel after it. With no usual,
    /// where the callouts say nothing, <c>tight</c> when the most would run it dry, else <c>yes</c>. Null with no reading now.
    /// </summary>
    private static string? Enough(double? afterMedian, double? afterMost) =>
        afterMost is not { } most ? null
            : afterMedian < 0 ? StoreTables.No
            : most < 0 ? StoreTables.Tight
            : StoreTables.Yes;

    /// <summary>What the tank would still hold, never below 0: null where it would run dry or with no reading.</summary>
    private static double? Left(double? left) => left >= 0 ? left : null;

    /// <summary>
    /// What the tank would lack, as a positive share of at least <see cref="LeastShort"/>: null where it would hold fuel
    /// or with no reading.
    /// </summary>
    private static double? Short(double? left) => left < 0 ? Math.Max(-left.Value, LeastShort) : null;

    /// <summary>
    /// The player's and the ship's readings, banded by <see cref="ReadingQueries"/> as the state note is, so that a view
    /// and the note never disagree: each figure as the layer holds it, unrounded (the column's unit rounds it when it is
    /// read), each band worked out from the unrounded
    /// reading by <see cref="StatusBands"/>' one table and a fixed word of its own, <c>unknown</c> where the layer holds no
    /// value. With no stream, no row; with no ship seated, no row of the ship or of its warnings.
    /// </summary>
    private static void Readings(StoreRows rows, NowReadings? readings, DateTimeOffset time)
    {
        if (readings?.Player is { } player)
        {
            var read = ReadingQueries.Result(player);
            var moments = readings.Moments;
            rows.Add(StoreTables.Player,
                player.Health, read.Health!.Band, player.Oxygen, read.Oxygen!.Band, player.Hunger, read.Food!.Band, player.Thirst, read.Drink!.Band,
                player.BodyTemperature, read.BodyTemperature!.Band, player.HeartRate, read.HeartRate!.Band, read.Breathable!.Band,
                player.OutsideTemperature, player.CrimeStat,
                Since(moments.CrimeStatRaised, time), moments.Wound, Since(moments.WoundAt, time));
        }

        if (readings?.Ship is not { Ship: not null } ship)
        {
            return;
        }

        var status = ReadingQueries.Result(ship);
        var hydrogen = ReadingQueries.Result(readings.Hydrogen);
        var lit = status.Count != StatusBands.Unknown;
        rows.Add(StoreTables.Ship,
            HistoryAdapter.ShipName(ship.Ship), status.Power!.Band, status.ShieldPower!.Band, status.Gear!.Band, status.Vtol!.Band, status.Landed!.Band,
            ship.Hydrogen, ship.Quantum, hydrogen.Lasts ?? hydrogen.Note, ship.Decoys, ship.Noise,
            ship.Hull, status.Hull!.Band, ship.Shields, status.Shields!.Band,
            lit ? (long)status.Warnings!.Count : null, lit ? null : StatusBands.Unknown);
        foreach (var warning in status.Warnings!)
        {
            rows.Add(StoreTables.Warnings, warning.Light, warning.Level);
        }
    }

    /// <summary>The minutes from a moment to <paramref name="time"/>, never below 0; null with no moment.</summary>
    private static double? Since(DateTimeOffset? moment, DateTimeOffset time) =>
        moment is { } at ? Math.Max((time - at).TotalMinutes, 0) : null;

    private static StoreRows State(StoreRows rows, TripNow trip, PlaceIndex? places, bool chartsDated)
    {
        // Where the player is, by the store of places (docs/locations.md "Where the Player Is"); with no store, the
        // stop or the route's start as the ledger names them.
        string? place, body = null, system = null;
        if (places?.PlayerAt(trip.Start, trip.Stop, trip.Target) is { } at)
        {
            place = at.Name;
            body = places.BodyOf(at)?.Name;
            system = places.SystemOf(at)?.Name;
        }
        else
        {
            place = places is null ? trip.Stop ?? trip.Start : null;
        }

        var target = HistoryAdapter.Named(trip.Target, places).Name;

        // The jurisdiction last entered, cleaned and cut as every name from the game.
        var jurisdiction = trip.Jurisdiction is { } entered && GameName.Of(entered) is { Text.Length: > 0 } clean ? clean.Text : null;
        // Charts dated alone still give a row, so that an answer about a place says so while the game is not running.
        if (place is null && trip.Ship is null && target is null && jurisdiction is null && !chartsDated)
        {
            return rows;
        }

        // A fuel is a reading only once it has been above 0 since the player sat down (docs/ledger-legs.md "The Ship's Fuel").
        var seated = trip.Ship is not null;
        rows.Add(StoreTables.State,
            place, body, system, HistoryAdapter.ShipName(trip.Ship), trip.Ship,
            seated ? (trip.Pilot ? StoreTables.Yes : StoreTables.No) : null,
            seated && trip.HydrogenSeen ? trip.Hydrogen : null,
            seated && trip.QuantumSeen ? trip.Quantum : null,
            target,
            seated ? (trip.Landed ? StoreTables.Yes : StoreTables.No) : null,
            jurisdiction,
            chartsDated ? StoreTables.Yes : StoreTables.No);
        return rows;
    }
}

/// <summary>
/// What the game-state layer shows of the player and the ship at the moment a query is asked, each read on the
/// dispatcher as <see cref="ReadingQueries"/> reads it: null for the player or the ship with no stream.
/// </summary>
/// <param name="Hydrogen">The hydrogen now, from which how long it lasts at this burn is worked out.</param>
/// <param name="Moments">The log's moments held (<see cref="LogMomentsNow"/>), given in the player's row; none by default.</param>
internal sealed record NowReadings(PlayerNow? Player, ShipNow? Ship, HydrogenNow Hydrogen, HeldMoments Moments = default);
