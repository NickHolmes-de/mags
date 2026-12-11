using Mags.Ledger;
using Mags.Places;

namespace Mags.App;

/// <summary>
/// When the crew member's store is filled (docs/crew-member-store.md "The Tables"): <c>history</c> is built
/// again when the ledger's file, the store of places or the contracts' factions have changed since its last build,
/// before a query reads it; and
/// <c>now</c> is written just before a query runs, and never kept. The places are not its to write: the universe's file
/// is loaded into <c>universe</c> as it is read (<see cref="PlacesStatus"/>), so that the load is the write. The adapters
/// map each source, and every write is made on the dispatcher, through the store's own connections; the ledger is read
/// and derived off it.
/// </summary>
/// <param name="store">The store it writes, which it owns.</param>
/// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
/// <param name="stamp">The ledger's file's length and last write, read before each check, which tells a change by this app or by <c>label</c>.</param>
/// <param name="local">The PC's time zone, which the dates and months are in.</param>
/// <param name="places">The store of places now; null for none.</param>
/// <param name="trip">What the game shows now.</param>
/// <param name="readings">The player's and the ship's readings now, read on the dispatcher; null for none.</param>
/// <param name="chartsDated">Whether the store of places is from another build than the game's (<see cref="PlacesStatus.ChartsDated"/>), read on the dispatcher with the store; null for never.</param>
/// <param name="time">The clock an open run's age is told by; the system's by default. History is built again each hour, so that an age is never an hour out of date.</param>
/// <param name="factions">The universe's files' factions of contracts now (docs/ledger-runs.md "A Contract's Faction"), read off the dispatcher; none by default. History is built again when they change.</param>
/// <param name="contracts">The contracts held in this run of the game (<see cref="ContractsNow"/>), read on the dispatcher; none by default.</param>
/// <param name="commands">Every fixed phrase with whether its action has a key now (<see cref="PhraseList.Now"/>), read on the dispatcher; none by default.</param>
/// <param name="post">Posts to the dispatcher. An item it drops, as after the dispatcher completes, leaves a wait to its cancellation.</param>
internal sealed class StoreFill(
    CrewStore store,
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
    Func<FileStamp> stamp,
    TimeZoneInfo local,
    Func<PlaceIndex?> places,
    Func<TripNow> trip,
    Action<Action> post,
    TimeProvider? time = null,
    Func<NowReadings>? readings = null,
    Func<bool>? chartsDated = null,
    Func<ContractFactions>? factions = null,
    Func<HeldContracts>? contracts = null,
    Func<CommandKeys>? commands = null) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    // What history was last built from; read and written only under the gate.
    private (FileStamp Ledger, PlaceIndex? Places, DateTimeOffset Hour, ContractFactions? Factions)? _built;

    // The commands' keys last read, written again by the briefing's write, which reads none, so that a query racing it
    // never finds commands empty; read and written only on the dispatcher.
    private CommandKeys? _keys;

    /// <summary>The store's databases, for the queries' read-only connection.</summary>
    public IReadOnlyList<(string Schema, string Uri)> Databases => store.Databases;

    /// <summary>The store of places now, for the places' functions a query calls; null for none.</summary>
    public PlaceIndex? Places => places();

    /// <summary>
    /// What a query does first: builds <c>history</c> again if the ledger, the store of places or the factions have changed since its
    /// last build, then writes <c>now</c>, so that a query reads neither stale.
    /// </summary>
    public async Task BeforeQueryAsync(CancellationToken cancellation)
    {
        await HistoryAsync(cancellation);
        await NowAsync(cancellation);
    }

    /// <summary>
    /// Builds <c>history</c> again when the ledger's file, the store of places or the factions have changed since its last build:
    /// the file is read and the model derived off the dispatcher, and the tables written on it. A second call meanwhile
    /// waits for the first, and then finds nothing changed.
    /// </summary>
    /// <returns>Whether it was built.</returns>
    public async Task<bool> HistoryAsync(CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            // The stamp is taken before the read, so that a write made meanwhile is built at the next call.
            var now = (time ?? TimeProvider.System).GetUtcNow();
            // The factions are read off the dispatcher, since a first read deserializes every universe's file.
            var current = factions is null ? null : await Task.Run(factions, cancellation);
            var built = (stamp(), places(), new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero), current);
            if (_built is { } last && last.Ledger == built.Item1 && ReferenceEquals(last.Places, built.Item2) && last.Hour == built.Item3 && ReferenceEquals(last.Factions, built.Item4))
            {
                return false;
            }

            var records = await load(cancellation);
            var rows = HistoryAdapter.Rows(records, local, built.Item2, time, built.Item4);
            await OnDispatcher(() => store.Write(rows), cancellation);
            _built = built;
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Writes <c>now</c> from what the game shows, on the dispatcher. The trip's fuel is worked out from the ledger's
    /// records, read here and not kept, and only when a ship and a target are set, since else it holds only the reason.
    /// The contracts' factions are read off the dispatcher, and only while a contract is held.
    /// </summary>
    /// <param name="stateOnly">
    /// Writes <c>now</c> for the briefing, which reads only its state (docs/voice-llm-briefing.md "Where and the Ship"):
    /// neither the ledger's records nor the factions are read, so the trip's fuel holds only its reason and a contract's
    /// faction may be unknown, and the commands' keys are the last read, until the next query writes <c>now</c> whole before it reads it.
    /// </param>
    public async Task NowAsync(CancellationToken cancellation, bool stateOnly = false)
    {
        // What the game shows is read on the dispatcher, where the game-state layer and the contracts held change it,
        // and the bindings the commands' keys are worked out from are read.
        TripNow? now = null;
        NowReadings? read = null;
        HeldContracts? held = null;
        CommandKeys? keys = null;
        await OnDispatcher(
            () =>
            {
                now = trip();
                read = readings?.Invoke();
                held = contracts?.Invoke();
                keys = _keys = stateOnly ? _keys : commands?.Invoke();
            },
            cancellation);
        var records = !stateOnly && now!.Ship is not null && now.Target is not null ? await load(cancellation) : null;
        var known = !stateOnly && held is { Contracts.Count: > 0 } && factions is not null ? await Task.Run(factions, cancellation) : null;
        var at = (time ?? TimeProvider.System).GetUtcNow();
        // The store and whether it is dated are read together on the dispatcher, where both change.
        await OnDispatcher(() => store.Write(NowAdapter.Rows(now!, places(), records, read, chartsDated?.Invoke() ?? false, held, known, at, keys)), cancellation);
    }

    /// <summary>The store it writes, which the universe's file is loaded into (<see cref="PlacesStatus"/>).</summary>
    public CrewStore Store => store;

    private Task OnDispatcher(Action write, CancellationToken cancellation)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            // A caller that has stopped waiting wants nothing written.
            if (cancellation.IsCancellationRequested)
            {
                done.SetCanceled(cancellation);
                return;
            }

            try
            {
                write();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });

        // Once the caller has stopped waiting, nothing else observes a failure, which the next build tries again.
        _ = done.Task.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return done.Task.WaitAsync(cancellation);
    }

    public void Dispose()
    {
        _gate.Dispose();
        store.Dispose();
    }
}

/// <summary>A file's length and last write, which tell that it changed; both 0 for a file that is missing.</summary>
internal readonly record struct FileStamp(long Length, DateTime Written)
{
    /// <summary>The stamp of the file at <paramref name="path"/> now.</summary>
    public static FileStamp Of(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new FileStamp(file.Length, file.LastWriteTimeUtc) : default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Gone or locked between the check and the read: taken as missing, so that the next check builds again.
            return default;
        }
    }
}
