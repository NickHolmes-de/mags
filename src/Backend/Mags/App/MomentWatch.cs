using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// What the game shows at a tick, for the moments (docs/voice-callouts.md "The Moments"), read on the dispatcher.
/// </summary>
/// <param name="InUniverse">The game runs and the stream is up, so that there is a situation.</param>
/// <param name="Session">The recorder's session, the one the player is in; null for none.</param>
/// <param name="Seated">Seated in a ship (<c>CurrentTrip</c>).</param>
/// <param name="Landed">That ship landed.</param>
/// <param name="Stop">The key of the stop, the destination of the last jump arrived, as the store of places names it; null when it names none.</param>
/// <param name="InPort">Seated in a ship that is landed, or on foot inside an armistice zone, as the <c>in port</c> situation reads it.</param>
/// <param name="FireLit">A <c>hit</c> or <c>misl</c> warning lit now.</param>
/// <param name="FuelLow">The hydrogen at this burn low, as the <c>fuel low</c> situation reads it.</param>
/// <param name="LastDied">The time of the log's last death line; null for none.</param>
/// <param name="Trouble">The situation <c>under fire</c>, <c>just died</c> or <c>fuel low</c>, or a major item in the state note.</param>
internal sealed record MomentNow(
    bool InUniverse,
    DateTimeOffset? Session = null,
    bool Seated = false,
    bool Landed = false,
    string? Stop = null,
    bool InPort = false,
    bool FireLit = false,
    bool FuelLow = false,
    DateTimeOffset? LastDied = null,
    bool Trouble = false)
{
    /// <summary>Out of the universe: no stream, or the game not running.</summary>
    public static MomentNow Away { get; } = new(InUniverse: false);
}

/// <summary>
/// What a moment due must find besides the game, read by the app only as one falls due (docs/voice-callouts.md "When He
/// Never Speaks").
/// </summary>
/// <param name="Held">A push-to-talk button held.</param>
/// <param name="AnswerBusy">An answer, a clip or the tone queued or playing.</param>
/// <param name="DebriefBusy">A debrief due, waiting or playing.</param>
/// <param name="CalloutBusy">A callout waiting or playing.</param>
/// <param name="Silent">The silent mode on.</param>
/// <param name="VoiceLoaded">The speaking voice loaded.</param>
/// <param name="KeySet">The LLM's key set.</param>
/// <param name="Wanted">The Remarks switch on and no mute (<see cref="RemarkSwitch.Wanted"/>).</param>
internal sealed record MomentGate(
    bool Held = false,
    bool AnswerBusy = false,
    bool DebriefBusy = false,
    bool CalloutBusy = false,
    bool Silent = false,
    bool VoiceLoaded = true,
    bool KeySet = true,
    bool Wanted = true);

/// <summary>A second passed, with what the game shows now.</summary>
internal sealed record MomentTick(DateTimeOffset Time, MomentNow Now);

/// <summary>The recorder confirmed a refill of the hydrogen.</summary>
internal sealed record MomentRefilled(DateTimeOffset Time);

/// <summary>An exchange of the player's started (<paramref name="InFlight"/>) or ended, a spoken or a typed one.</summary>
internal sealed record MomentExchange(DateTimeOffset Time, bool InFlight);

/// <summary>The speaker started a line, of whatever kind, so that the app has said something.</summary>
internal sealed record MomentSaid(DateTimeOffset Time);

/// <summary>The keys of the stops where a ship was lost in an earlier session, as the store of places names them.</summary>
internal sealed record MomentLossStops(IReadOnlySet<string> Stops);

/// <summary>
/// What the moments' watch is fed: a case of its own for each kind of input, so that a new one is a compile error until
/// <see cref="MomentWatch.Take"/> handles it.
/// </summary>
internal union MomentInput(MomentTick, MomentRefilled, MomentExchange, MomentSaid, MomentLossStops);

/// <summary>The rule that dropped a moment due, in the order they are checked (docs/voice-callouts.md "When He Never Speaks").</summary>
internal enum MomentRule
{
    /// <summary>Another moment fell due with it, first in the table's order, and opened.</summary>
    OneAtATime,

    /// <summary>Under fire, just died, fuel low, or a major item in the state note.</summary>
    Trouble,

    /// <summary>A push-to-talk button held.</summary>
    Held,

    /// <summary>An exchange of the player's in flight, its answer queued or playing, or one ended in the last 2 minutes.</summary>
    Exchange,

    /// <summary>A debrief due, waiting or playing.</summary>
    Debrief,

    /// <summary>A callout waiting or playing.</summary>
    Callout,

    /// <summary>The silent mode.</summary>
    Silent,

    /// <summary>The speaking voice not loaded.</summary>
    NoVoice,

    /// <summary>No key set.</summary>
    NoKey,

    /// <summary>The Remarks switch off, or "mute callouts".</summary>
    Switch,

    /// <summary>Four moments opened in the last 60 minutes.</summary>
    Hourly,

    /// <summary>A moment opened in the last 10 minutes.</summary>
    Gap,
}

/// <summary>A moment due: opened when <paramref name="DroppedBy"/> is null, else dropped by that rule.</summary>
internal readonly record struct MomentDue(Moment Moment, MomentRule? DroppedBy);

/// <summary>
/// Opens Mags's moments (docs/voice-callouts.md "Mags's Moments"): it follows what the game shows each second, the
/// refills, the player's exchanges, what the app says and the stops of earlier losses, and gives each moment due, the
/// first in the table's order opened, under the bounds and every rule of "When He Never Speaks", and the rest dropped,
/// never held. A plain class, fed on the dispatcher, so that a test drives it with made-up input and a made-up clock.
/// </summary>
/// <param name="gate">What a moment due must find besides the game, read only as one falls due.</param>
internal sealed class MomentWatch(Func<MomentGate> gate)
{
    /// <summary>How long a landing or a refill settles before it opens a moment, so that a bounce or a climb opens none.</summary>
    public static readonly TimeSpan Settled = TimeSpan.FromSeconds(30);

    /// <summary>How long after the take-off a landing is back in port, so that a hop between pads is not.</summary>
    public static readonly TimeSpan BackInPortAfter = TimeSpan.FromMinutes(10);

    /// <summary>How long after neither fire warning was last lit a fight is over.</summary>
    public static readonly TimeSpan FightOverAfter = TimeSpan.FromMinutes(2);

    /// <summary>How long in port with no exchange and nothing said is a long quiet.</summary>
    public static readonly TimeSpan LongQuietAfter = TimeSpan.FromMinutes(20);

    /// <summary>How long after the session's start its moment opens.</summary>
    public static readonly TimeSpan SessionStartAfter = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The latest after its start a session's moment may open, so that a session already under way, as after the app's
    /// restart or a stream that came up late, opens none.
    /// </summary>
    public static readonly TimeSpan SessionStartUntil = TimeSpan.FromMinutes(10);

    /// <summary>How long after an exchange of the player's ended no moment opens.</summary>
    public static readonly TimeSpan AfterExchange = TimeSpan.FromMinutes(2);

    /// <summary>The most moments opened in any <see cref="Hour"/>.</summary>
    public const int MostInAnHour = 4;

    /// <summary>The window of <see cref="MostInAnHour"/>.</summary>
    public static readonly TimeSpan Hour = TimeSpan.FromMinutes(60);

    /// <summary>The least time between two moments opened.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromMinutes(10);

    private readonly List<DateTimeOffset> _opened = [];
    private readonly HashSet<string> _visited = new(StringComparer.Ordinal);
    private IReadOnlySet<string> _lossStops = new HashSet<string>(StringComparer.Ordinal);

    private DateTimeOffset? _session;
    private bool _sessionHandled;

    private bool _seated;
    private bool _landed;
    private DateTimeOffset? _landedAt;
    private DateTimeOffset? _tookOffAt;

    private bool _fuelWasLow;
    private DateTimeOffset? _refilledAt;

    private bool _fought;
    private DateTimeOffset? _lastLit;

    private DateTimeOffset? _inPortSince;
    private bool _quietHandled;

    private int _exchangesInFlight;
    private DateTimeOffset? _exchangeEnded;
    private DateTimeOffset? _lastHeard;

    /// <summary>
    /// Takes one input; a tick gives the moments due at it, the first opened or dropped by the first rule that fails,
    /// and every other dropped as one at a time, or by that rule. Every other input gives none.
    /// </summary>
    public IReadOnlyList<MomentDue> Take(MomentInput input)
    {
        switch (input)
        {
            case MomentTick tick:
                return Tick(tick.Time, tick.Now);
            case MomentRefilled refilled:
                if (_fuelWasLow)
                {
                    _refilledAt = refilled.Time;
                }

                return [];
            case MomentExchange exchange:
                // Counted, so that an exchange the player moved on from, ending after the next began, never clears it.
                _exchangesInFlight = exchange.InFlight ? _exchangesInFlight + 1 : Math.Max(0, _exchangesInFlight - 1);
                _lastHeard = exchange.Time;
                if (!exchange.InFlight)
                {
                    _exchangeEnded = exchange.Time;
                }

                return [];
            case MomentSaid said:
                _lastHeard = said.Time;
                return [];
            case MomentLossStops stops:
                _lossStops = stops.Stops;
                return [];
        }

        return [];
    }

    private List<MomentDue> Tick(DateTimeOffset now, MomentNow game)
    {
        if (!game.InUniverse)
        {
            Away();
            return [];
        }

        if (game.Session != _session)
        {
            _session = game.Session;
            _sessionHandled = false;
            _visited.Clear();
        }

        Follow(now, game);

        var due = new List<Moment>();
        DateTimeOffset? landedAt = _landedAt is { } at && now - at >= Settled ? at : null;
        var landing = landedAt is not null;
        if (landing)
        {
            // Each landing is taken once, by whichever moments it opens.
            _landedAt = null;
        }

        if (landing && game.Stop is { } stop && _lossStops.Contains(stop) && _visited.Add(stop))
        {
            due.Add(Moment.PlaceOfLoss);
        }

        if (_fuelWasLow && (landing || (_refilledAt is { } refilled && now - refilled >= Settled)))
        {
            _fuelWasLow = false;
            _refilledAt = null;
            due.Add(Moment.CloseCall);
        }

        if (_fought && _lastLit is { } lit && now - lit >= FightOverAfter)
        {
            _fought = false;
            if (game.Seated && !(game.LastDied >= lit))
            {
                due.Add(Moment.FightOver);
            }
        }

        if (landing && game.Stop is not null && _tookOffAt is { } tookOff && landedAt - tookOff >= BackInPortAfter)
        {
            due.Add(Moment.BackInPort);
        }

        if (_inPortSince is { } since && !_quietHandled && _exchangesInFlight == 0 && now - Latest(since, _lastHeard) >= LongQuietAfter)
        {
            _quietHandled = true;
            due.Add(Moment.LongQuiet);
        }

        if (_session is { } start && !_sessionHandled && now - start >= SessionStartAfter)
        {
            _sessionHandled = true;
            if (now - start <= SessionStartUntil)
            {
                due.Add(Moment.SessionStart);
            }
        }

        if (due.Count == 0)
        {
            return [];
        }

        due.Sort();
        var first = due[0];
        var rule = Check(now, game);

        // The rest are dropped by the rule that dropped the first, or as one at a time when it opened.
        var result = new List<MomentDue> { new(first, rule) };
        result.AddRange(due.Skip(1).Select(moment => new MomentDue(moment, rule ?? MomentRule.OneAtATime)));
        return result;
    }

    /// <summary>Follows the landing, the take-off, the fuel, the fire and the stay in port from the last tick to this.</summary>
    private void Follow(DateTimeOffset now, MomentNow game)
    {
        var flying = _seated && !_landed;
        if (game.Seated && game.Landed && !(_seated && _landed))
        {
            // Only a landing from flight, so that sitting down in a ship already landed is none.
            _landedAt = flying ? now : null;
        }
        else if (!game.Seated || !game.Landed)
        {
            _landedAt = null;
        }

        if (game.Seated && !game.Landed && _seated && _landed)
        {
            // A new flight: a fuel scare of the last one that opened no close call, as when the player left the seat
            // before the landing settled, is not carried into this one.
            _tookOffAt = now;
            _fuelWasLow = false;
            _refilledAt = null;
        }

        _seated = game.Seated;
        _landed = game.Landed;

        if (game.FuelLow)
        {
            _fuelWasLow = true;
        }

        if (game.FireLit)
        {
            _fought |= game.Seated;
            _lastLit = now;
        }

        if (game.InPort)
        {
            _inPortSince ??= now;
        }
        else
        {
            // The stay ends at a take-off or on leaving the armistice zone, so that the next may have its long quiet.
            _inPortSince = null;
            _quietHandled = false;
        }
    }

    /// <summary>Out of the universe: what was followed of the flight, the fight and the stay is forgotten.</summary>
    private void Away()
    {
        _seated = _landed = false;
        _landedAt = _tookOffAt = _refilledAt = _lastLit = _inPortSince = null;
        _fuelWasLow = _fought = _quietHandled = false;
    }

    /// <summary>The first rule that keeps the moment back, in the order of <see cref="MomentRule"/>; null when it opens, which counts it.</summary>
    private MomentRule? Check(DateTimeOffset now, MomentNow game)
    {
        if (game.Trouble)
        {
            return MomentRule.Trouble;
        }

        var held = gate();
        MomentRule? rule = held switch
        {
            { Held: true } => MomentRule.Held,
            _ when _exchangesInFlight > 0 || held.AnswerBusy || now - _exchangeEnded < AfterExchange => MomentRule.Exchange,
            { DebriefBusy: true } => MomentRule.Debrief,
            { CalloutBusy: true } => MomentRule.Callout,
            { Silent: true } => MomentRule.Silent,
            { VoiceLoaded: false } => MomentRule.NoVoice,
            { KeySet: false } => MomentRule.NoKey,
            { Wanted: false } => MomentRule.Switch,
            _ => null,
        };
        if (rule is not null)
        {
            return rule;
        }

        _opened.RemoveAll(at => now - at >= Hour);
        if (_opened.Count >= MostInAnHour)
        {
            return MomentRule.Hourly;
        }

        if (_opened.Count > 0 && now - _opened[^1] < Gap)
        {
            return MomentRule.Gap;
        }

        _opened.Add(now);
        return null;
    }

    private static DateTimeOffset Latest(DateTimeOffset at, DateTimeOffset? other) => other is { } then && then > at ? then : at;

    /// <summary>What the log says of a rule, never which moment (DATA-19).</summary>
    public static string Words(MomentRule rule) => rule switch
    {
        MomentRule.OneAtATime => "another opened with it",
        MomentRule.Trouble => "the player is in trouble",
        MomentRule.Held => "a push-to-talk button is held",
        MomentRule.Exchange => "an exchange of the player's is under way or just ended",
        MomentRule.Debrief => "a debrief is due",
        MomentRule.Callout => "a callout waits",
        MomentRule.Silent => "the silent mode is on",
        MomentRule.NoVoice => "the speaking voice is not loaded",
        MomentRule.NoKey => "no key is set",
        MomentRule.Switch => "the remarks are off or muted",
        MomentRule.Hourly => "four opened in the last hour",
        MomentRule.Gap => "one opened in the last 10 minutes",
        _ => throw new ArgumentOutOfRangeException(nameof(rule)),
    };
}
