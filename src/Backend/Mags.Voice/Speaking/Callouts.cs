using Mags.GameState;

namespace Mags.Voice.Speaking;

/// <summary>
/// The rules of the callouts (docs/voice-callouts.md "When the App Speaks Unasked", "The Callouts"): a plain class, fed
/// its input with the time and returning the lines due, so that a test drives each rule with made-up readings and a
/// made-up clock. The LLM is never on this path. At most one callout is said in 30 seconds, whichever it is; one due
/// within that gap waits, and is dropped once it has waited 30 seconds. A callout is said only while the player is in the
/// universe, and nothing is due while the callouts are switched off or muted.
/// </summary>
/// <remarks>
/// Fed on the dispatcher; <see cref="StillDue"/> is asked on the speaker's thread just before a line is shown, so one lock
/// guards the state.
/// </remarks>
public sealed class Callouts
{
    /// <summary>The least time between two callouts, and the longest one waits.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(30);

    /// <summary>How long the hydrogen must stay below a threshold before its callout is due.</summary>
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(15);

    /// <summary>The hydrogen's thresholds in minutes, most urgent last, each with its line.</summary>
    public static IReadOnlyList<(double Minutes, string Line)> HydrogenThresholds { get; } =
    [
        (10, FixedLines.HydrogenTenMinutes),
        (5, FixedLines.HydrogenFiveMinutes),
        (2, FixedLines.HydrogenTwoMinutes),
    ];

    /// <summary>How long after a destination's callout a target set to it again calls again, without a refill between.</summary>
    public static readonly TimeSpan TripRepeat = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The trip's lines of a kind: when a usual leg would run the tank dry, and when only the leg that used the most
    /// would. Every kind has its lines, so that none is skipped.
    /// </summary>
    public static (string NotEnough, string Tight) TripLines(FuelKind kind) =>
        kind == FuelKind.Hydrogen
            ? (FixedLines.HydrogenNotEnough, FixedLines.HydrogenTight)
            : (FixedLines.QuantumNotEnough, FixedLines.QuantumTight);

    private readonly Dictionary<string, DateTimeOffset> _tripsCalled = new(StringComparer.Ordinal);
    private readonly HashSet<string> _tripDue = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly DateTimeOffset?[] _below = new DateTimeOffset?[3];
    private readonly bool[] _played = new bool[3];
    private readonly List<(string Line, DateTimeOffset Since)> _waiting = [];
    private DateTimeOffset? _lastPlayed;

    private double? _minutes;
    private bool _pilot;
    private bool _landed;
    private bool _inUniverse;
    private bool _enabled = true;
    private bool _muted;

    /// <summary>Whether the callouts are switched on, by the tray's lasting setting.</summary>
    public bool Enabled
    {
        get
        {
            lock (_gate)
            {
                return _enabled;
            }
        }

        set
        {
            lock (_gate)
            {
                _enabled = value;
                _waiting.Clear();
            }
        }
    }

    /// <summary>Whether "mute callouts" holds, in memory only, until "callouts on" or the session's end.</summary>
    public bool Muted
    {
        get
        {
            lock (_gate)
            {
                return _muted;
            }
        }

        set
        {
            lock (_gate)
            {
                _muted = value;
                _waiting.Clear();
            }
        }
    }

    /// <summary>Takes one input, and returns the lines to say now: none, or one.</summary>
    public IReadOnlyList<string> Take(CalloutInput input)
    {
        lock (_gate)
        {
            Action take = input switch
            {
                HydrogenMinutes hydrogen => () => _minutes = hydrogen.Minutes,
                FlightState flight => () => Fly(flight),
                Refilled => () =>
                {
                    Reset();
                    ForgetTrips();
                },
                TripFuel trip => () => Trip(trip),

                // Time passing only: the rules below look at the clock.
                CalloutTick => () => { },
            };
            take();

            Hydrogen(input.Time);
            return Next(input.Time);
        }
    }

    /// <summary>Whether a callout's condition still holds, asked just before it is shown.</summary>
    public bool StillDue(string line)
    {
        lock (_gate)
        {
            if (_tripDue.Contains(line))
            {
                return _pilot && _inUniverse;
            }

            var index = HydrogenIndex(line);
            return index >= 0 && Flying && _minutes < HydrogenThresholds[index].Minutes;
        }
    }

    private bool Flying => _pilot && !_landed && _inUniverse;

    /// <summary>Where the player is now; a landing resets the hydrogen's callouts.</summary>
    private void Fly(FlightState flight)
    {
        if (flight.Landed && !_landed)
        {
            Reset();
        }

        (_pilot, _landed, _inUniverse) = (flight.Pilot, flight.Landed, flight.InUniverse);
    }

    private bool Silent => !_enabled || _muted;

    /// <summary>
    /// Hydrogen at this burn: a threshold is due once the minutes left have stayed below it for 15 seconds, and is said
    /// once, until the minutes rise above one and a half times it, the tank is refilled, or the player lands. Of
    /// several due at once, the most urgent is said, and the others count as said.
    /// </summary>
    private void Hydrogen(DateTimeOffset now)
    {
        var flying = Flying && _minutes is not null;
        int? due = null;
        for (var i = 0; i < HydrogenThresholds.Count; i++)
        {
            var threshold = HydrogenThresholds[i].Minutes;
            if (!flying || _minutes >= threshold)
            {
                _below[i] = null;
            }
            else
            {
                _below[i] ??= now;
            }

            if (_minutes > threshold * 1.5)
            {
                _played[i] = false;
            }

            if (_below[i] is { } since && now - since >= Hold && !_played[i])
            {
                due = i;
            }
        }

        if (due is not { } most)
        {
            return;
        }

        for (var i = 0; i <= most; i++)
        {
            if (_below[i] is not null)
            {
                _played[i] = true;
            }
        }

        if (!Silent)
        {
            _waiting.RemoveAll(w => HydrogenIndex(w.Line) >= 0);
            _waiting.Add((HydrogenThresholds[most].Line, now));
        }
    }

    /// <summary>
    /// Fuel for the trip: when a usual leg would run the tank dry, "not enough"; when only the leg that used the most
    /// would, "tight"; nothing when both leave fuel. Once for each destination, and again only for a target set after a
    /// refill or 10 minutes after its last callout. Only seated as the pilot, in the universe.
    /// </summary>
    private void Trip(TripFuel trip)
    {
        _tripDue.Clear();
        _waiting.RemoveAll(w => IsTripLine(w.Line));
        if (!_pilot || !_inUniverse)
        {
            return;
        }

        var lines = new List<string>();
        foreach (var kind in trip.Kinds)
        {
            var kindLines = TripLines(kind.Kind);
            if (kind.LeftAfterMedian < 0)
            {
                lines.Add(kindLines.NotEnough);
            }
            else if (kind.LeftAfterMost < 0)
            {
                lines.Add(kindLines.Tight);
            }
        }

        if (lines.Count == 0 || (_tripsCalled.TryGetValue(trip.Destination, out var called) && trip.Time - called < TripRepeat))
        {
            return;
        }

        // A callout due while silenced counts as said, so that nothing stale is said once the mute ends.
        _tripsCalled[trip.Destination] = trip.Time;
        if (Silent)
        {
            return;
        }

        foreach (var line in lines)
        {
            _tripDue.Add(line);
            _waiting.Add((line, trip.Time));
        }
    }

    /// <summary>A refill makes every destination call again, and drops a trip's callout waiting, since the tank is no longer what it spoke of.</summary>
    private void ForgetTrips()
    {
        _tripsCalled.Clear();
        _tripDue.Clear();
        _waiting.RemoveAll(w => IsTripLine(w.Line));
    }

    private static bool IsTripLine(string line) => FuelKinds.All.Select(TripLines).Any(c => c.NotEnough == line || c.Tight == line);

    /// <summary>The next callout waiting, once the gap since the last has passed; one that waited too long is dropped.</summary>
    private List<string> Next(DateTimeOffset now)
    {
        _waiting.RemoveAll(w => now - w.Since > Gap);
        if (Silent || _waiting.Count == 0 || (_lastPlayed is { } last && now - last < Gap))
        {
            return [];
        }

        var (line, _) = _waiting[0];
        _waiting.RemoveAt(0);
        _lastPlayed = now;
        return [line];
    }

    private void Reset()
    {
        Array.Clear(_below);
        Array.Clear(_played);
        _waiting.RemoveAll(w => HydrogenIndex(w.Line) >= 0);
    }

    private static int HydrogenIndex(string line)
    {
        for (var i = 0; i < HydrogenThresholds.Count; i++)
        {
            if (HydrogenThresholds[i].Line == line)
            {
                return i;
            }
        }

        return -1;
    }
}
