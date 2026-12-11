using Mags.GameState;
using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// What the situation needs that the game-state layer does not keep (docs/voice-llm-briefing.md "The Situation"):
/// which of the <c>hit</c> and <c>misl</c> warnings is lit and when the last went out, the time of the log's last
/// death, the time of the last credit, and whether the hydrogen at this burn is low, held below the callout's first
/// threshold as the callout is and latched until it rises above 15 minutes. It works the situation out from these and
/// the ship and the zone now. A plain class, fed and read on the dispatcher, so that a test drives it with made-up
/// input.
/// </summary>
/// <param name="time">The clock, for a light that goes unknown, which carries no time.</param>
internal sealed class SituationWatch(TimeProvider time)
{
    /// <summary>The warnings that make the player under fire, by their keys as the stream names them.</summary>
    public static IReadOnlyList<string> FireWarnings { get; } = ["hit", "misl"];

    /// <summary>How long after a fire warning was last lit the player is still under fire.</summary>
    public static readonly TimeSpan UnderFireFor = TimeSpan.FromSeconds(60);

    /// <summary>How long after the log's death line the player has just died.</summary>
    public static readonly TimeSpan JustDiedFor = TimeSpan.FromMinutes(10);

    /// <summary>How long after a credit the player has just been paid.</summary>
    public static readonly TimeSpan JustPaidFor = TimeSpan.FromMinutes(5);

    /// <summary>The minutes of hydrogen at this burn below which the fuel is low: the callout's first threshold.</summary>
    public const double FuelLowBelow = 10;

    /// <summary>The minutes the hydrogen must rise above before the fuel is no longer low.</summary>
    public const double FuelLowUntilAbove = 15;

    private readonly HashSet<string> _lit = new(StringComparer.Ordinal);
    private DateTimeOffset? _wentOut;
    private DateTimeOffset? _died;
    private DateTimeOffset? _paid;
    private double? _balance;
    private DateTimeOffset? _belowSince;
    private bool _fuelLatched;

    /// <summary>
    /// Whether the hydrogen at this burn is low at <paramref name="now"/>: below <see cref="FuelLowBelow"/> for
    /// <see cref="Callouts.Hold"/>, as the callout must be before it is due, or latched since.
    /// </summary>
    public bool FuelLow(DateTimeOffset now) => _fuelLatched || (_belowSince is { } since && now - since >= Callouts.Hold);

    /// <summary>Whether a fire warning is lit now, so that a fight is over only once neither has been for a while (docs/voice-callouts.md "The Moments").</summary>
    public bool FireLit => _lit.Count > 0;

    /// <summary>A fire warning's value as the layer shows it: lit only when telemetry shows it at a level.</summary>
    public void Warning(string key, SignalValue? value)
    {
        if (value is { Source: SignalSource.Telemetry } shown && StatusBands.IsLit(shown.State))
        {
            _lit.Add(key);
        }
        else if (_lit.Remove(key))
        {
            _wentOut = value?.Time ?? time.GetUtcNow();
        }
    }

    /// <summary>The log's death line, at its time.</summary>
    public void Died(DateTimeOffset at) => _died = at;

    /// <summary>The time of the log's last death line; null for none (docs/voice-llm-briefing.md "This Session").</summary>
    public DateTimeOffset? LastDied => _died;

    /// <summary>
    /// A new balance: a rise is a credit, as the recorder records it. A balance unknown while the stream is up, as a
    /// frame without the <c>actor</c> part, is kept across, as the recorder counts a rise across it as a credit it saw.
    /// </summary>
    public void Balance(ReadingValue? value)
    {
        if (value is null)
        {
            return;
        }

        if (_balance is { } before && value.Number > before)
        {
            _paid = value.Time;
        }

        _balance = value.Number;
    }

    /// <summary>
    /// The stream gone down, as when it ends or breaks or the game stops: the balance is forgotten, so that the first
    /// after it is a new baseline and no credit, as the ledger counts a change across the gap as unwatched.
    /// </summary>
    public void StreamDown() => _balance = null;

    /// <summary>
    /// The minutes of hydrogen at this burn at <paramref name="at"/>, as the callouts take them: low once below
    /// <see cref="FuelLowBelow"/> for <see cref="Callouts.Hold"/>, and no longer low above <see cref="FuelLowUntilAbove"/>
    /// or with no reading, as when the player lands or leaves the seat.
    /// </summary>
    public void Hydrogen(DateTimeOffset at, double? minutes)
    {
        if (minutes is not { } left || left > FuelLowUntilAbove)
        {
            _fuelLatched = false;
            _belowSince = null;
        }
        else if (left < FuelLowBelow)
        {
            _belowSince ??= at;
        }
        else
        {
            // Back above the threshold: a hold that was met stays latched, and one that was not is dropped, as the callout's is.
            _fuelLatched = FuelLow(at);
            _belowSince = null;
        }
    }

    /// <summary>
    /// The situation now: the first that holds, in the order of <see cref="Situation"/>; none with no stream.
    /// </summary>
    /// <param name="ship">The ship now, null with no stream, as <see cref="ShipNow.From"/> gives it.</param>
    /// <param name="armistice">The <c>armistice</c> signal's state, <c>inside</c>, <c>outside</c> or null when not known.</param>
    public Situation? Of(ShipNow? ship, string? armistice, DateTimeOffset now)
    {
        if (ship is null)
        {
            return null;
        }

        var seated = ship.Ship is not null;
        if (seated && (_lit.Count > 0 || Within(_wentOut, UnderFireFor)))
        {
            return Situation.UnderFire;
        }

        if (Within(_died, JustDiedFor))
        {
            return Situation.JustDied;
        }

        if (seated && FuelLow(now))
        {
            return Situation.FuelLow;
        }

        if (Within(_paid, JustPaidFor))
        {
            return Situation.JustPaid;
        }

        if (seated ? ship.Landed : armistice == GameSignals.Inside)
        {
            return Situation.InPort;
        }

        return seated ? Situation.InFlight : Situation.OnFoot;

        bool Within(DateTimeOffset? at, TimeSpan span) => at is { } then && now - then <= span;
    }
}
