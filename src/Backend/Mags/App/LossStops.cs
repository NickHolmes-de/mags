using Mags.Ledger;
using Mags.Logging;
using Mags.Places;

namespace Mags.App;

/// <summary>
/// The stops where a ship was lost in an earlier session (docs/voice-callouts.md "The Moments", #717), for the place of
/// loss: each loss's stop at its time (docs/ledger-measures.md "What a Loss Cost"), as the store of places names it, by
/// its key. Derived off the dispatcher from the ledger's records, once for each session and store of places, since an
/// earlier session's losses do not change while this one runs, and handed back on the dispatcher. A failure is logged
/// by its type alone, leaves the stops as they were, and is tried again a minute later, so that a passing error never
/// silences the place of loss for the session.
/// </summary>
/// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
/// <param name="local">The PC's time zone, which the report is worked out in.</param>
/// <param name="post">Posts to the dispatcher.</param>
/// <param name="derived">Takes the stops derived, on the dispatcher.</param>
internal sealed class LossStops(
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
    TimeZoneInfo local,
    Action<Action> post,
    Action<IReadOnlySet<string>> derived,
    AppLog log)
{
    /// <summary>How long after a failed derivation it is tried again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    // On the dispatcher: the session and store the last derivation was started for, and when one that failed may be
    // tried again.
    private (DateTimeOffset Session, PlaceIndex Places)? _for;
    private DateTimeOffset? _retryAt;

    /// <summary>The derivation last started, so that a test can wait for it.</summary>
    internal Task Deriving { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// On the dispatcher, at each tick: starts a derivation for <paramref name="session"/> and <paramref name="places"/>
    /// unless one was started for them, or one failed less than a minute before. With no session or no store, none: no
    /// stop can be named.
    /// </summary>
    public void Follow(DateTimeOffset now, DateTimeOffset? session, PlaceIndex? places)
    {
        if (session is not { } start || places is null || (_for is { } last && last.Session == start && ReferenceEquals(last.Places, places)) || now < _retryAt)
        {
            return;
        }

        var key = (start, places);
        _for = key;
        _retryAt = null;
        Deriving = Task.Run(async () =>
        {
            try
            {
                var records = await load(CancellationToken.None).ConfigureAwait(false);
                var stops = Of(LedgerMeasures.Report(records, local), start, places);
                post(() =>
                {
                    if (_for == key)
                    {
                        derived(stops);
                    }
                });
            }
            catch (Exception e)
            {
                log.Error("The stops of earlier losses could not be read", e);
                post(() =>
                {
                    if (_for == key)
                    {
                        _for = null;
                        _retryAt = now + RetryAfter;
                    }
                });
            }
        });
    }

    /// <summary>The keys of the stops of the losses of every session but <paramref name="session"/> that the store names.</summary>
    internal static IReadOnlySet<string> Of(MoneyReport report, DateTimeOffset session, PlaceIndex places)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Losses
            .Where(loss => loss.Session != session && loss.Stop is not null)
            .Select(loss => StopNames.PlaceOf(loss.Stop!, places)?.Key)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }
}
