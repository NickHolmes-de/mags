using System.Globalization;
using Mags.Calendar;
using Mags.GameState;
using Mags.Ledger;
using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// When a debrief is given, and its figures (docs/voice-debriefs.md "When One Is Given", "What It Covers"): the rules
/// decide, never the LLM. A run's debrief follows a check 2 minutes after each credit (<see cref="Balance"/>), for the
/// newest run closed in the last session after the last one debriefed, so that a run is debriefed once. A session's
/// follows its end as <c>left</c> or <c>quit</c> (<see cref="Took"/>), when it closed a run. "Debrief" and "debrief
/// session" ask for one at any time (<see cref="Requested"/>). The waits are <see cref="DebriefWaits"/>'s, and each
/// debrief is given off the dispatcher. The figures come from <see cref="LedgerMeasures"/> and <see
/// cref="LedgerDebriefs"/>, rounded by <c>Figures</c>, as every figure the tools send is, and reach the LLM only as the
/// allow-list's records.
/// </summary>
/// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
/// <param name="post">Posts to the dispatcher, where the waits end.</param>
/// <param name="wanted">Whether a debrief may be given unasked: <see cref="Wanted"/> of the app's state now.</param>
/// <param name="factions">The universe's files' factions of contracts now, which name a run's faction (docs/ledger-runs.md "A Contract's Faction"); none by default.</param>
internal sealed class DebriefTriggers(
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
    Debriefs debriefs,
    TimeZoneInfo local,
    TimeProvider time,
    Action<Action> post,
    Func<bool> wanted,
    AppLog log,
    Func<ContractFactions>? factions = null) : IDisposable
{
    /// <summary>The ends a session's debrief follows; one that ends as <c>game_stopped</c>, as after a crash, gets none.</summary>
    public static IReadOnlyList<string> DebriefedEnds { get; } = [SessionEnds.Left, SessionEnds.Quit];

    private readonly Lock _gate = new();
    private readonly HashSet<(RunActivity Activity, DateTimeOffset Start)> _runsDebriefed = [];
    private readonly HashSet<DateTimeOffset> _sessionsDebriefed = [];
    private readonly DebriefWaits _waits = new(time, post, wanted, log);
    private DateTimeOffset? _lastWorkEnd;

    // The balance last read, so that a rise is a credit; on the dispatcher only.
    private double? _balance;

    /// <summary>The last debrief handed off the dispatcher, so that a test can wait for it.</summary>
    internal Task Giving { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Whether a debrief is due or being given, on the dispatcher: a wait runs, or one handed off the dispatcher has not
    /// ended, so that a moment never opens over it (docs/voice-callouts.md "When He Never Speaks"). One queued to the
    /// speaker is the speaker's to say.
    /// </summary>
    public bool Busy => _waits.Waiting || !Giving.IsCompleted;

    /// <summary>Whether a debrief may be given unasked: the debriefs switched on and not muted.</summary>
    public static bool Wanted(bool switchedOn, bool muted) => switchedOn && !muted;

    /// <summary>
    /// A new balance, on the dispatcher: a rise is a credit, which starts the 2 minutes again. A balance unknown while
    /// the stream is up is kept across, as the recorder counts a change across it as a credit it saw.
    /// </summary>
    public void Balance(ReadingValue? value)
    {
        if (value is null)
        {
            return;
        }

        var credit = _balance is { } before && value.Number > before;
        _balance = value.Number;
        if (credit)
        {
            _waits.Credit(() => Give(RunClosedAsync));
        }
    }

    /// <summary>
    /// One input of the recorder's, on the dispatcher: a leave or a quit, the ends of <see cref="DebriefedEnds"/>, starts
    /// its wait. The stream going down, as at a stall or the game's stop, forgets the balance, so that the first after
    /// it is a new baseline and no credit, as the ledger counts a change across the gap as unwatched.
    /// </summary>
    public void Took(GameEvent input)
    {
        if (input is StreamChanged { Up: false })
        {
            _balance = null;
        }

        if (input is ServerLeft or GameQuit)
        {
            _waits.SessionEnded(() => Give(SessionEndedAsync));
        }
    }

    /// <summary>"Debrief" or "debrief session", on the dispatcher.</summary>
    public void Requested(bool session) => Give(cancellation => RequestedAsync(session, cancellation));

    /// <summary>Ends both waits, as at voice's switch-off and at shutdown.</summary>
    public void Cancel() => _waits.Cancel();

    public void Dispose() => _waits.Dispose();

    /// <summary>The check 2 minutes after a credit: a run's debrief for the newest run closed since the last one.</summary>
    public async Task RunClosedAsync(CancellationToken cancellation = default)
    {
        var (records, report) = await LoadAsync(cancellation);
        if (LedgerDebriefs.Session(records, report) is not { } session)
        {
            return;
        }

        RunFigure? run;
        lock (_gate)
        {
            run = session.Runs
                .Where(r => !_runsDebriefed.Contains((r.Run.Activity, r.Run.Start)) && (_lastWorkEnd is null || r.Run.WorkEnd > _lastWorkEnd))
                .OrderByDescending(r => r.Run.WorkEnd)
                .FirstOrDefault();
            if (run is null)
            {
                return;
            }

            _runsDebriefed.Add((run.Run.Activity, run.Run.Start));
            _lastWorkEnd = run.Run.WorkEnd;
        }

        await debriefs.GiveAsync(RunFigures(report, run), cancellation);
    }

    /// <summary>After a session's end: its debrief, once, when it ended as left or quit and closed a run.</summary>
    public async Task SessionEndedAsync(CancellationToken cancellation = default)
    {
        var (records, report) = await LoadAsync(cancellation);
        if (LedgerDebriefs.Session(records, report) is not { } session || !DebriefedEnds.Contains(session.How) || session.Runs.Count == 0)
        {
            return;
        }

        lock (_gate)
        {
            if (!_sessionsDebriefed.Add(session.Start))
            {
                return;
            }
        }

        await debriefs.GiveAsync(SessionFigures(session), cancellation);
    }

    /// <summary>
    /// "Debrief": the last run closed in the last session, or that session so far with none; "debrief session": the
    /// session so far.
    /// </summary>
    public async Task RequestedAsync(bool session, CancellationToken cancellation = default)
    {
        var (records, report) = await LoadAsync(cancellation);
        if (LedgerDebriefs.Session(records, report) is not { } figure)
        {
            log.Info("No debrief was given, since the ledger holds no session");
            return;
        }

        if (!session && figure.Runs.OrderByDescending(r => r.Run.WorkEnd).FirstOrDefault() is { } run)
        {
            await debriefs.GiveAsync(RunFigures(report, run), cancellation);
            return;
        }

        await debriefs.GiveAsync(SessionFigures(figure), cancellation);
    }

    /// <summary>A closed run as a debrief gives it, its date in <paramref name="local"/> time.</summary>
    internal static RunResult Run(RunFigure figure, TimeZoneInfo local) => new(
        figure.Run.Activity.Name,
        figure.Ship is { } ship ? GameName.OfShip(ship) : null,
        figure.Run.Faction is { } faction ? GameName.Of(faction) : null,
        LocalCalendar.DayOf(LocalCalendar.LocalDate(figure.Run.WorkEnd!.Value, local)),
        Figures.Aeuc(figure.Profit),
        Figures.Hours(figure.Hours),
        figure.Rate is { } rate ? Figures.Aeuc(rate) : null,
        Figures.Aeuc(figure.RunningCosts));

    /// <summary>A run's figures, with its place among the last ten of its activity where there are four or more.</summary>
    internal RunDebriefFigures RunFigures(MoneyReport report, RunFigure run)
    {
        var comparison = LedgerDebriefs.Compare(report, run);
        return new RunDebriefFigures(
            Run(run, local),
            comparison is { } c ? Ordinal(c.Place) : null,
            comparison is { } of ? Figures.Count(of.Of) : null,
            comparison is { } median ? Figures.Aeuc(median.MedianRate) : null);
    }

    /// <summary>A session's figures: its runs up to five, the most profitable first, with the count of the rest.</summary>
    internal SessionDebriefFigures SessionFigures(SessionFigure session) => new(
        Figures.Hours(session.Hours),
        [.. session.Runs.Take(5).Select(r => Run(r, local))],
        session.Runs.Count > 5 ? session.Runs.Count - 5 : null,
        Figures.Count(session.Runs.Count),
        Figures.Aeuc(session.Profit),
        session.Rate is { } rate ? Figures.Aeuc(rate) : null,
        Figures.Aeuc(session.RunningCosts),
        Figures.Count(session.Legs),
        Figures.Count(session.OpenRuns),
        Figures.Count(session.Unplaced));

    /// <summary>An ordinal in digits: 1st, 2nd, 3rd, 4th, 11th, 21st.</summary>
    internal static string Ordinal(int number)
    {
        var suffix = (number % 100) is 11 or 12 or 13 ? "th" : (number % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th",
        };
        return number.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>Gives a debrief off the dispatcher; a failure is logged by its type.</summary>
    private void Give(Func<CancellationToken, Task> give) => Giving = Task.Run(async () =>
    {
        try
        {
            await give(CancellationToken.None);
        }
        catch (Exception e)
        {
            log.Error("A debrief failed", e);
        }
    });

    private async Task<(IReadOnlyList<LedgerRecord> Records, MoneyReport Report)> LoadAsync(CancellationToken cancellation)
    {
        var records = await load(cancellation);
        return (records, LedgerMeasures.Report(records, local, factions?.Invoke()));
    }
}
