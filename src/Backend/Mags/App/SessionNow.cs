using Mags.Ledger;
using Mags.Logging;
using Mags.Places;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// What has happened this session, for the briefing (docs/voice-llm-briefing.md "This Session"): the last run closed,
/// the last stop, the last ship lost, from the ledger, and a death, from the log's death line. The session is the
/// recorder's, the one the player is in now, so that a session the ledger holds cut short is never taken for it. The
/// ledger's part is derived off the dispatcher and kept while the ledger's file, the session and the store of places
/// are the same, so that an exchange in a quiet moment derives nothing. In play the recorder writes between most
/// exchanges, so a derivation past <paramref name="time"/> gives the last one finished for this session, a write or
/// two behind, and goes on, so that the next exchange finds it done; one runs at a time, so that writes never pile
/// derivations up.
/// </summary>
/// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
/// <param name="stamp">The ledger's file's length and last write, which tells a change.</param>
/// <param name="local">The PC's time zone, which the report is worked out in.</param>
/// <param name="post">Posts to the dispatcher, where the session, the death and the store of places are read.</param>
/// <param name="now">The session the player is in, null for none, and the time of the log's last death line, null for none; read on the dispatcher.</param>
/// <param name="places">The store of places now, which names the last stop; null for none; read on the dispatcher.</param>
/// <param name="time">The longest an exchange waits for a derivation; <see cref="Time"/> by default.</param>
internal sealed class SessionNow(
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
    Func<FileStamp> stamp,
    TimeZoneInfo local,
    Action<Action> post,
    Func<(DateTimeOffset? Session, DateTimeOffset? Died)> now,
    Func<PlaceIndex?> places,
    AppLog log,
    TimeSpan? time = null)
{
    /// <summary>The longest an exchange waits for a derivation before it gives the last one finished, or none.</summary>
    public static readonly TimeSpan Time = TimeSpan.FromMilliseconds(250);

    // Read and written only under the gate.
    private readonly Lock _gate = new();
    private (FileStamp Ledger, DateTimeOffset Session, PlaceIndex? Places)? _for;
    private Task<SessionEvents>? _derived;
    private (DateTimeOffset Session, SessionEvents Events)? _done;

    /// <summary>
    /// What has happened this session; null outside a session, or when the ledger's part can't be read in time, and then
    /// the log says why, by a fixed sentence or the failure's type alone (DATA-6).
    /// </summary>
    public async Task<SessionEvents?> ReadAsync(CancellationToken cancellation)
    {
        try
        {
            return await ReadOrThrowAsync(cancellation).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            log.Info("The briefing's session was left out: the ledger took too long");
            return null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.Error("The briefing's session could not be read", e);
            return null;
        }
    }

    private async Task<SessionEvents?> ReadOrThrowAsync(CancellationToken cancellation)
    {
        var read = new TaskCompletionSource<((DateTimeOffset? Session, DateTimeOffset? Died) Now, PlaceIndex? Places)>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                read.TrySetResult((now(), places()));
            }
            catch (Exception e)
            {
                read.TrySetException(e);
            }
        });
        var ((session, died), index) = await read.Task.WaitAsync(cancellation).ConfigureAwait(false);
        if (session is not { } start)
        {
            return null;
        }

        SessionEvents events;
        try
        {
            events = await Derived(start, index).WaitAsync(time ?? Time, cancellation).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            lock (_gate)
            {
                if (_done is not { } done || done.Session != start)
                {
                    throw;
                }

                events = done.Events;
            }
        }

        return events with { Died = died >= start };
    }

    /// <summary>
    /// The derivation for this session: one still running for it, whatever write it was started at; the one kept while
    /// nothing it read has changed; else a new one.
    /// </summary>
    private Task<SessionEvents> Derived(DateTimeOffset session, PlaceIndex? index)
    {
        var key = (stamp(), session, index);
        lock (_gate)
        {
            // A derivation that failed is not kept, so that the next exchange tries again.
            if (_derived is { IsCompleted: false } running && _for?.Session == session)
            {
                return running;
            }

            if (_derived is { IsCompletedSuccessfully: true } kept && _for is { } last && last.Ledger == key.Item1 && last.Session == session && ReferenceEquals(last.Places, index))
            {
                return kept;
            }

            _for = key;
            _derived = Task.Run(async () =>
            {
                var records = await load(CancellationToken.None).ConfigureAwait(false);
                var events = Of(records, LedgerMeasures.Report(records, local), session, index);
                lock (_gate)
                {
                    _done = (session, events);
                }

                return events;
            });

            // An exchange that stopped waiting leaves no one to observe a failure, which the next exchange tries again.
            _ = _derived.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            return _derived;
        }
    }

    /// <summary>
    /// The ledger's part of the session that started at <paramref name="session"/>: its last run closed, by the end of
    /// its work; its last stop, the destination of its last jump arrived, only as <paramref name="places"/> names it,
    /// never by the log's raw name;
    /// and its last ship lost. No death: that is the log's, read as the exchange starts.
    /// </summary>
    internal static SessionEvents Of(IReadOnlyList<LedgerRecord> records, MoneyReport report, DateTimeOffset session, PlaceIndex? places)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(report);
        var run = report.Runs
            .Where(figure => figure.Run.Session == session && figure.Run.WorkEnd is not null)
            .MaxBy(figure => figure.Run.WorkEnd);
        // The stop in effect at the session's last record, as a payment's is found (LedgerLegs.StopAt).
        var stop = records.LastOrDefault(record => record.Session == session) is { } last ? LedgerLegs.StopAt(records)(last.Time) : null;
        var loss = report.Losses.LastOrDefault(lost => lost.Session == session);
        return new SessionEvents(
            run is null ? null : Run(run),
            stop is not null && places is not null && StopNames.PlaceOf(stop, places) is { } place ? GameName.Of(place.Name) : null,
            loss is null ? null : new SessionLoss(loss.Ship == LedgerMeasures.NoShip ? null : GameName.OfShip(loss.Ship), Reason(HistoryAdapter.LossReason(loss.Reason))),
            Died: false);
    }

    /// <summary>A closed run as the briefing words it: its activity, ship and which way its profit went.</summary>
    private static SessionRun? Run(RunFigure figure)
    {
        SessionActivity? activity = figure.Run.Activity.Name switch
        {
            Activities.Contract => SessionActivity.Contract,
            Activities.Trade => SessionActivity.Trade,
            Activities.Mining => SessionActivity.Mining,
            Activities.Salvage => SessionActivity.Salvage,
            _ => null,
        };
        if (activity is not { } known)
        {
            return null;
        }

        var outcome = figure.Profit > 0 ? SessionOutcome.Profit : figure.Profit < 0 ? SessionOutcome.Loss : SessionOutcome.Even;
        return new SessionRun(known, GameName.OfShip(figure.Ship), outcome);
    }

    /// <summary>A loss's reason as <c>losses</c> words it, as the briefing's enum; null for none.</summary>
    private static SessionLossReason? Reason(string? word) => word switch
    {
        null => null,
        "combat" => SessionLossReason.Combat,
        "collision" => SessionLossReason.Collision,
        "self_destruct" => SessionLossReason.SelfDestruct,
        "boundary" => SessionLossReason.Boundary,
        "critical_failure" => SessionLossReason.CriticalFailure,
        _ => SessionLossReason.Other,
    };
}
