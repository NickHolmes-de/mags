using Mags.App;
using Mags.Ledger;
using Mags.Logging;
using Mags.Places;
using Mags.Tests.Places;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>
/// What has happened this session, for the briefing (docs/voice-llm-briefing.md "This Session"): the last run closed,
/// the last stop and the last ship lost of the recorder's session alone, from the ledger, and a death since it started,
/// with the ledger's part derived once while nothing it reads has changed.
/// </summary>
public sealed class SessionNowTests : IDisposable
{
    private static readonly DateTimeOffset Before = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT" };

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private List<LedgerRecord> _records = Ledger();
    private int _loads;
    private FileStamp _stamp = new(1, DateTime.UnixEpoch);
    private DateTimeOffset? _session = T0;
    private DateTimeOffset? _died;

    public SessionNowTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose() => _logText.Dispose();

    private static DateTimeOffset At(DateTimeOffset session, int minutes, int seconds = 0) => session.AddMinutes(minutes).AddSeconds(seconds);

    private static LedgerRecord Balance(DateTimeOffset session, int minutes, long value, int seconds = 0) =>
        new() { Kind = LedgerKinds.Balance, Time = At(session, minutes, seconds), Session = session, Value = value, At = OnFoot };

    private static LedgerRecord Contract(DateTimeOffset session, int minutes, string state, string id) => new()
    {
        Kind = LedgerKinds.Contract, Time = At(session, minutes), Session = session, State = state, Contract = id, Source = ContractSources.Log,
        Definition = "Example_Bounty_Hard",
    };

    private static LedgerRecord Arrived(DateTimeOffset session, int minutes, string to) => new()
    {
        Kind = LedgerKinds.Quantum, Time = At(session, minutes), Session = session, State = "arrived", At = OnFoot with { Destination = to },
    };

    /// <summary>
    /// An earlier session with a run, a stop and a loss of its own, then this one: a contract run closed in profit at 30
    /// minutes, a jump arrived at Kesh Gateway and a Gladius self-destructed.
    /// </summary>
    private static List<LedgerRecord> Ledger() =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = Before, Session = Before },
        new() { Kind = LedgerKinds.SessionInGame, Time = Before, Session = Before },
        Balance(Before, 1, 50_000),
        Contract(Before, 2, ContractStates.Taken, "old"),
        Contract(Before, 20, ContractStates.Completed, "old"),
        Balance(Before, 20, 40_000, 1),
        Arrived(Before, 30, "halden_point"),
        new() { Kind = LedgerKinds.ShipLost, Time = At(Before, 40), Session = Before, ShipClass = "DRAK_Cutlass_Black", Reason = "Combat" },
        new() { Kind = LedgerKinds.SessionEnd, Time = At(Before, 50), Session = Before, How = SessionEnds.Left },
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Balance(T0, 1, 10_000),
        Contract(T0, 2, ContractStates.Taken, "a"),
        Contract(T0, 30, ContractStates.Completed, "a"),
        Balance(T0, 30, 30_000, 1),
        Arrived(T0, 35, "ooc_kesh_gateway"),
        new() { Kind = LedgerKinds.ShipLost, Time = At(T0, 45), Session = T0, ShipClass = "AEGS_Gladius", Reason = "SelfDestruct" },
    ];

    private SessionNow Now(PlaceIndex? places) => new(
        _ =>
        {
            _loads++;
            return Task.FromResult<IReadOnlyList<LedgerRecord>>([.. _records.OrderBy(record => record.Time)]);
        },
        () => _stamp,
        TimeZoneInfo.Utc,
        action => action(),
        () => (_session, _died),
        () => places,
        _log,
        Long);

    /// <summary>A limit no derivation of a test reaches, so that a slow machine fails no test but the one past its time.</summary>
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task ReadAsync_ThisSession_GivesItsLastRunStopAndLoss_AndNothingOfTheOneBefore()
    {
        var events = await Now(TestPlaces.Index()).ReadAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(events);
        Assert.Equal(SessionActivity.Contract, events.LastRun?.Activity);
        Assert.Equal(SessionOutcome.Profit, events.LastRun?.Outcome);
        Assert.Equal("Kesh Gateway", events.LastStop?.Text);
        Assert.Equal("Gladius", events.Loss?.Ship?.Text);
        Assert.Equal(SessionLossReason.SelfDestruct, events.Loss?.Reason);
        Assert.False(events.Died);
    }

    [Fact]
    public async Task ReadAsync_ASessionJustJoined_GivesNothingYet()
    {
        var start = T0.AddHours(2);
        _records = [.. Ledger(), new() { Kind = LedgerKinds.SessionStart, Time = start, Session = start }];
        _session = start;

        Assert.Equal(SessionEvents.None, await Now(TestPlaces.Index()).ReadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAsync_OutsideASession_IsNull_AndReadsNoLedger()
    {
        _session = null;

        Assert.Null(await Now(TestPlaces.Index()).ReadAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, _loads);
    }

    [Fact]
    public async Task ReadAsync_AStopTheStoreOfPlacesDoesntKnow_OrNoStore_IsLeftOut()
    {
        _records = [.. Ledger(), Arrived(T0, 50, "MISSION_QT_Beacon_42")];

        Assert.Null((await Now(TestPlaces.Index()).ReadAsync(TestContext.Current.CancellationToken))?.LastStop);
        Assert.Null((await Now(null).ReadAsync(TestContext.Current.CancellationToken))?.LastStop);
    }

    [Fact]
    public async Task ReadAsync_ADeathSinceTheSessionStarted_IsSaid_AndOneBeforeIsNot()
    {
        var now = Now(TestPlaces.Index());

        _died = At(Before, 40);
        Assert.False((await now.ReadAsync(TestContext.Current.CancellationToken))?.Died);
        _died = At(T0, 44);
        Assert.True((await now.ReadAsync(TestContext.Current.CancellationToken))?.Died);
    }

    [Fact]
    public async Task ReadAsync_NothingChanged_DerivesOnce_AndALedgerWrittenSince_DerivesAgain()
    {
        var now = Now(TestPlaces.Index());

        await now.ReadAsync(TestContext.Current.CancellationToken);
        await now.ReadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, _loads);

        _stamp = new(2, DateTime.UnixEpoch);
        await now.ReadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task ReadAsync_ALedgerThatCantBeRead_GivesNone_LoggedByItsType_AndIsTriedAgain()
    {
        var fails = true;
        var now = new SessionNow(
            _ => fails ? Task.FromException<IReadOnlyList<LedgerRecord>>(new InvalidDataException("a secret path")) : Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            () => _stamp,
            TimeZoneInfo.Utc,
            action => action(),
            () => (_session, _died),
            () => null,
            _log,
            Long);

        Assert.Null(await now.ReadAsync(TestContext.Current.CancellationToken));
        Assert.Contains("InvalidDataException", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("a secret path", _logText.ToString(), StringComparison.Ordinal);

        fails = false;
        Assert.NotNull(await now.ReadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAsync_ALedgerPastItsTime_IsLeftOut_AndTheNextExchangeFindsItDone()
    {
        var loaded = new TaskCompletionSource<IReadOnlyList<LedgerRecord>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var now = new SessionNow(_ => loaded.Task, () => _stamp, TimeZoneInfo.Utc, action => action(), () => (_session, _died), () => null, _log, TimeSpan.FromMilliseconds(50));

        Assert.Null(await now.ReadAsync(TestContext.Current.CancellationToken));
        Assert.Contains("the ledger took too long", _logText.ToString(), StringComparison.Ordinal);

        loaded.SetResult([.. _records.OrderBy(record => record.Time)]);
        await WhenDoneAsync(now);
        Assert.Equal(SessionActivity.Contract, (await now.ReadAsync(TestContext.Current.CancellationToken))?.LastRun?.Activity);
    }

    [Fact]
    public async Task ReadAsync_ALedgerWrittenSinceThatTakesTooLong_GivesTheLastDerived_AndStartsOneDerivationAtATime()
    {
        var loads = new List<TaskCompletionSource<IReadOnlyList<LedgerRecord>>>();
        var now = new SessionNow(
            _ =>
            {
                var load = new TaskCompletionSource<IReadOnlyList<LedgerRecord>>(TaskCreationOptions.RunContinuationsAsynchronously);
                loads.Add(load);
                return load.Task;
            },
            () => _stamp,
            TimeZoneInfo.Utc,
            action => action(),
            () => (_session, _died),
            () => null,
            _log,
            TimeSpan.FromMilliseconds(50));
        var first = now.ReadAsync(TestContext.Current.CancellationToken);
        await WaitForAsync(() => loads.Count == 1);
        loads[0].SetResult([.. _records.OrderBy(record => record.Time)]);
        await first;
        await WhenDoneAsync(now);
        Assert.Single(loads);

        // A write: the next derivation hangs, so the last one is given, and further writes meanwhile start none.
        _stamp = new(2, DateTime.UnixEpoch);
        Assert.Equal(SessionActivity.Contract, (await now.ReadAsync(TestContext.Current.CancellationToken))?.LastRun?.Activity);
        _stamp = new(3, DateTime.UnixEpoch);
        Assert.NotNull(await now.ReadAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, loads.Count);
    }

    /// <summary>Waits until <paramref name="done"/> holds, up to a few seconds.</summary>
    private static async Task WaitForAsync(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(done());
    }

    /// <summary>Waits until a read of <paramref name="now"/> no longer times out, so that its derivation has finished.</summary>
    private async Task WhenDoneAsync(SessionNow now)
    {
        for (var i = 0; i < 100; i++)
        {
            var before = _logText.ToString().Length;
            if (await now.ReadAsync(TestContext.Current.CancellationToken) is not null && _logText.ToString().Length == before)
            {
                return;
            }
        }
    }
}
