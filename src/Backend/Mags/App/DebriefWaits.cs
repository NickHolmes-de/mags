using Mags.Logging;

namespace Mags.App;

/// <summary>
/// The waits before an unasked debrief (docs/voice-debriefs.md "When One Is Given"): 2 minutes after a credit for a
/// run's, and 10 seconds after a session's end for a session's. Whether debriefs are wanted is checked when the wait
/// starts and again when it ends, so that one muted, switched off or left without voice meanwhile is never asked for.
/// Every method runs on the dispatcher, and the timers post their end to it.
/// </summary>
/// <param name="post">Posts to the dispatcher.</param>
/// <param name="wanted">Whether a debrief may be given unasked: the debriefs switched on and not muted.</param>
internal sealed class DebriefWaits(TimeProvider time, Action<Action> post, Func<bool> wanted, AppLog log) : IDisposable
{
    /// <summary>How long after a credit a run's debrief may be due, so that the entries just after it join its run.</summary>
    public static readonly TimeSpan RunWait = TimeSpan.FromMinutes(2);

    /// <summary>How long after a session's end its debrief is looked for, so that the ledger holds its end.</summary>
    public static readonly TimeSpan SessionEndWait = TimeSpan.FromSeconds(10);

    private ITimer? _run;
    private ITimer? _session;

    /// <summary>Whether a wait runs, so that a debrief may be due (docs/voice-callouts.md "When He Never Speaks").</summary>
    public bool Waiting => _run is not null || _session is not null;

    /// <summary>A credit: starts the 2 minutes again, after which <paramref name="give"/> looks for a run's debrief.</summary>
    public void Credit(Action give)
    {
        if (!wanted())
        {
            return;
        }

        _run?.Dispose();
        ITimer? timer = null;
        timer = After(RunWait, "run", give, () =>
        {
            if (_run is not { } running || !ReferenceEquals(running, timer))
            {
                return false;
            }

            running.Dispose();
            _run = null;
            return true;
        });
        _run = timer;
    }

    /// <summary>A session's end: after 10 seconds, <paramref name="give"/> looks for its debrief.</summary>
    public void SessionEnded(Action give)
    {
        if (!wanted())
        {
            return;
        }

        _session?.Dispose();
        ITimer? timer = null;
        timer = After(SessionEndWait, "session", give, () =>
        {
            if (_session is not { } running || !ReferenceEquals(running, timer))
            {
                return false;
            }

            running.Dispose();
            _session = null;
            return true;
        });
        _session = timer;
    }

    /// <summary>Ends both waits, as at voice's switch-off and at shutdown.</summary>
    public void Cancel()
    {
        _run?.Dispose();
        _run = null;
        _session?.Dispose();
        _session = null;
    }

    public void Dispose() => Cancel();

    /// <param name="ended">
    /// Forgets the timer, on the dispatcher, as its wait ends; false when it was replaced or cancelled after its end was
    /// posted, so that a wait a new credit started again, or one cancelled, gives nothing.
    /// </param>
    private ITimer After(TimeSpan wait, string kind, Action give, Func<bool> ended) =>
        time.CreateTimer(_ => post(() =>
        {
            if (!ended())
            {
                return;
            }

            if (wanted())
            {
                give();
            }
            else
            {
                log.Info($"The {kind}'s debrief was not looked for, since debriefs were silenced while it waited");
            }
        }), null, wait, Timeout.InfiniteTimeSpan);
}
