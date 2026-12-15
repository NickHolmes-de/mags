using System.Collections.Concurrent;
using Mags.App.Actions;
using Mags.Logging;
using Mags.Protocol;
using Mags.Tests.Voice;

namespace Mags.Tests.App.Actions;

public sealed class ActionRunnerTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly TimerTime _time = new();
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly SemaphoreSlim _postedCount = new(0);
    private readonly List<AppMessage> _sent = [];
    private readonly List<(ActionKind, ActionOutcome)> _ended = [];
    private readonly ActionRunner _runner;

    public ActionRunnerTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _runner = new ActionRunner(
            item =>
            {
                _posted.Enqueue(item);
                _postedCount.Release();
            },
            _sent.Add,
            _time,
            _log);
        _runner.Ended += (kind, outcome) => _ended.Add((kind, outcome));
    }

    public void Dispose()
    {
        _runner.Dispose();
        _postedCount.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task Start_ActionDone_SendsItsStartAndItsEnd()
    {
        var id = _runner.Start(new AppAction(ActionKind.UpdateGameData, WhenWindowGoes.Cancel, (_, _) => Task.FromResult(ActionOutcome.Done)));
        await RunNextPostedAsync();

        Assert.Equal(1, id);
        Assert.Equal(
            [new AppMessage.ActionStarted(1, ActionKind.UpdateGameData), new AppMessage.ActionEnded(1, ActionKind.UpdateGameData, ActionOutcome.Done)],
            _sent);
        Assert.Equal([(ActionKind.UpdateGameData, ActionOutcome.Done)], _ended);
        Assert.False(_runner.IsRunning);
        Assert.Contains("The action UpdateGameData started", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("The action UpdateGameData ended: Done", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WhileOneRuns_RefusesTheSecondAndStartsTheNextOnceItEnds()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);

        Assert.Null(_runner.Start(new AppAction(ActionKind.PickButton, WhenWindowGoes.Cancel, (_, _) => Task.FromResult(ActionOutcome.Done))));
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.AnotherRuns), _sent[^1]);
        Assert.True(_runner.IsRunning);

        made.Finish(ActionOutcome.Done);
        await RunNextPostedAsync();

        Assert.Equal(2, _runner.Start(new AppAction(ActionKind.PickButton, WhenWindowGoes.Cancel, (_, _) => Task.FromResult(ActionOutcome.Done))));
    }

    [Fact]
    public async Task Report_ManyWithinAnInterval_SendsTheFirstAtOnceThenTheLatestOnce()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        var progress = await made.Started;

        progress.Report(new ActionStep.Share(0.1));
        await RunNextPostedAsync();
        progress.Report(new ActionStep.Share(0.2));
        progress.Report(new ActionStep.Share(0.3));

        Assert.Empty(_posted);
        Assert.Equal(ActionRunner.ProgressInterval, _time.LastDue);

        _time.Advance(ActionRunner.ProgressInterval);
        _time.FireAll();
        await RunNextPostedAsync();

        Assert.Equal(
            [new AppMessage.ActionProgress(1, new ActionStep.Share(0.1)), new AppMessage.ActionProgress(1, new ActionStep.Share(0.3))],
            _sent.OfType<AppMessage.ActionProgress>());
    }

    [Fact]
    public async Task Report_AfterAnInterval_SendsAtOnce()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        var progress = await made.Started;

        progress.Report(new ActionStep.Share(0.1));
        await RunNextPostedAsync();
        _time.Advance(ActionRunner.ProgressInterval);
        progress.Report(new ActionStep.Share(0.2));
        await RunNextPostedAsync();

        Assert.Equal(2, _sent.OfType<AppMessage.ActionProgress>().Count());
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public async Task Report_StillOwedAtTheEnd_IsDroppedForTheEnd()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        var progress = await made.Started;
        progress.Report(new ActionStep.Share(0.1));
        await RunNextPostedAsync();
        progress.Report(new ActionStep.Share(0.9));

        made.Finish(ActionOutcome.Done);
        await RunNextPostedAsync();
        _time.FireAll();
        while (_posted.TryDequeue(out var item))
        {
            item();
        }

        Assert.IsType<AppMessage.ActionEnded>(_sent[^1]);
        Assert.Single(_sent.OfType<AppMessage.ActionProgress>());
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public async Task Cancel_ItsId_EndsItCancelled()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        var id = _runner.Start(made.Action)!.Value;
        await made.Started;

        _runner.Cancel(id);
        await RunNextPostedAsync();

        Assert.Equal(new AppMessage.ActionEnded(id, ActionKind.Downloads, ActionOutcome.Cancelled), _sent[^1]);
        Assert.Contains("The action Downloads ended: Cancelled", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_AnotherId_IsIgnored()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        var id = _runner.Start(made.Action)!.Value;
        await made.Started;

        _runner.Cancel(id + 1);

        Assert.False(made.Token.IsCancellationRequested);
        made.Finish(ActionOutcome.Done);
        await RunNextPostedAsync();
    }

    [Fact]
    public async Task WindowGone_AnActionThatNeedsTheWindow_CancelsIt()
    {
        var made = new MadeUpAction(WhenWindowGoes.Cancel);
        _runner.Start(made.Action);
        await made.Started;

        _runner.WindowGone();
        await RunNextPostedAsync();

        Assert.Equal(ActionOutcome.Cancelled, Assert.IsType<AppMessage.ActionEnded>(_sent[^1]).Outcome);
    }

    [Fact]
    public async Task WindowGone_AnActionThatRunsToItsEnd_LeavesItToFinish()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        await made.Started;

        _runner.WindowGone();

        Assert.False(made.Token.IsCancellationRequested);
        Assert.True(_runner.IsRunning);
        made.Finish(ActionOutcome.Done);
        await RunNextPostedAsync();
        Assert.Equal(ActionOutcome.Done, Assert.IsType<AppMessage.ActionEnded>(_sent[^1]).Outcome);
    }

    [Fact]
    public async Task WindowConnected_WhileOneRuns_SendsItAndItsLatestProgress()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        var progress = await made.Started;
        progress.Report(new ActionStep.Share(0.4));
        await RunNextPostedAsync();
        _sent.Clear();

        _runner.WindowConnected();

        Assert.Equal([new AppMessage.ActionStarted(1, ActionKind.Downloads), new AppMessage.ActionProgress(1, new ActionStep.Share(0.4))], _sent);
    }

    [Fact]
    public async Task WindowConnected_AStepOwed_SendsOnlyTheStepSentAndTheOwedOneWhenDue()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        var progress = await made.Started;
        progress.Report(new ActionStep.Share(0.4));
        await RunNextPostedAsync();
        progress.Report(new ActionStep.Share(0.6));
        _sent.Clear();

        _runner.WindowConnected();
        _time.FireAll();
        await RunNextPostedAsync();

        Assert.Equal(
            [new AppMessage.ActionStarted(1, ActionKind.Downloads), new AppMessage.ActionProgress(1, new ActionStep.Share(0.4)), new AppMessage.ActionProgress(1, new ActionStep.Share(0.6))],
            _sent);
    }

    [Fact]
    public async Task Report_AShareOutsideItsRangeOrNoNumber_IsHeldInItOrDropped()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        var progress = await made.Started;

        progress.Report(new ActionStep.Share(double.NaN));
        Assert.Empty(_posted);
        progress.Report(new ActionStep.Share(1.5));
        await RunNextPostedAsync();

        Assert.Equal(new AppMessage.ActionProgress(1, new ActionStep.Share(1)), _sent[^1]);
    }

    [Fact]
    public void WindowConnected_NoneRuns_SendsNothing()
    {
        _runner.WindowConnected();

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Start_ActionThrows_EndsFailedAndLogsOnlyTheFailuresType()
    {
        _runner.Start(new AppAction(ActionKind.Downloads, WhenWindowGoes.RunOn, (_, _) => throw new IOException("C:\\Users\\someone\\secret")));
        await RunNextPostedAsync();

        Assert.Equal(ActionOutcome.Failed, Assert.IsType<AppMessage.ActionEnded>(_sent[^1]).Outcome);
        Assert.Contains("The action Downloads failed: IOException", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_WorkThatThenFindsItsPartsDisposed_EndsCancelledNotFailed()
    {
        var id = _runner.Start(new AppAction(ActionKind.Downloads, WhenWindowGoes.RunOn, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token).ContinueWith(_ => { }, TaskScheduler.Default);
            throw new ObjectDisposedException("HttpClient");
        }))!.Value;

        _runner.Cancel(id);
        await RunNextPostedAsync();

        Assert.Equal(ActionOutcome.Cancelled, Assert.IsType<AppMessage.ActionEnded>(_sent[^1]).Outcome);
        Assert.DoesNotContain("failed", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stop_CancelsTheActionRunning()
    {
        var made = new MadeUpAction(WhenWindowGoes.RunOn);
        _runner.Start(made.Action);
        await made.Started;

        _runner.Stop();

        Assert.True(made.Token.IsCancellationRequested);
        await RunNextPostedAsync();
    }

    /// <summary>Waits for the next item posted to the dispatcher, and runs it.</summary>
    private async Task RunNextPostedAsync()
    {
        Assert.True(await _postedCount.WaitAsync(Wait, TestContext.Current.CancellationToken));
        Assert.True(_posted.TryDequeue(out var item));
        item();
    }

    /// <summary>
    /// A made-up action of the downloads' kind, which runs until the test finishes it or its token is cancelled, and
    /// hands the test its progress as it starts.
    /// </summary>
    private sealed class MadeUpAction
    {
        private readonly TaskCompletionSource<IProgress<ActionStep>> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<ActionOutcome> _finish = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public MadeUpAction(WhenWindowGoes whenWindowGoes) => Action = new AppAction(ActionKind.Downloads, whenWindowGoes, RunAsync);

        public AppAction Action { get; }

        public Task<IProgress<ActionStep>> Started => _started.Task;

        public CancellationToken Token { get; private set; }

        public void Finish(ActionOutcome outcome) => _finish.SetResult(outcome);

        private async Task<ActionOutcome> RunAsync(IProgress<ActionStep> progress, CancellationToken cancellationToken)
        {
            Token = cancellationToken;
            _started.SetResult(progress);
            return await _finish.Task.WaitAsync(cancellationToken);
        }
    }
}
