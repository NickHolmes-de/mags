using System.Globalization;
using Mags.Protocol;
using MagsUI.Link;

namespace Mags.Tests.MagsUI.Link;

public sealed class BackgroundLinkTests : IDisposable
{
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly Queue<Func<PipeHandshake>> _outcomes = new();
    private readonly List<LinkState> _states = [];
    private readonly List<AppMessage.SettingsState> _settings = [];

    public void Dispose() => _stop.Dispose();

    [Fact]
    public void State_BeforeRunning_IsReaching()
    {
        var link = Link();

        Assert.IsType<Reaching>(link.State.Value);
        Assert.Equal("Reaching the background app…", link.State.Text);
    }

    [Fact]
    public async Task RunAsync_NoApp_SaysNotRunningOnceAndKeepsTrying()
    {
        _outcomes.Enqueue(() => new HandshakeUnreached());
        _outcomes.Enqueue(() => new HandshakeUnreached());
        _outcomes.Enqueue(() => new HandshakeUnreached());

        await Link().RunAsync(_stop.Token);

        var state = Assert.Single(_states);
        Assert.IsType<NotRunning>(state.Value);
        Assert.Empty(_outcomes);
    }

    [Fact]
    public async Task RunAsync_AppAnswersThenGoes_SaysConnectedThenNotRunning()
    {
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(new MemoryStream())));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value));
    }

    [Fact]
    public async Task RunAsync_AppStartsAfterTheWindow_ConnectsOnceItAnswers()
    {
        _outcomes.Enqueue(() => new HandshakeUnreached());
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(new MemoryStream())));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<NotRunning>(state.Value),
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value));
    }

    [Fact]
    public async Task RunAsync_FailureNotForeseen_SaysNotRunningAndKeepsTrying()
    {
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(new MemoryStream())));
        _outcomes.Enqueue(() => throw new InvalidOperationException("a failure the pipe's handling did not foresee"));
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(new MemoryStream())));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value),
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value));
    }

    [Fact]
    public async Task RunAsync_AppRefusesTheVersion_SaysSoAndStopsTrying()
    {
        _outcomes.Enqueue(() => new HandshakeRefused(RefusalReason.VersionDiffers, 6));
        _outcomes.Enqueue(() => throw new InvalidOperationException("tried again after a refusal"));

        await Link().RunAsync(_stop.Token);

        var state = Assert.Single(_states);
        Assert.IsType<TurnedAway>(state.Value);
        Assert.Equal($"This window can't work with the background app: it speaks protocol 6, and this window {Contract.ProtocolVersion}.", state.Text);
        Assert.Single(_outcomes);
    }

    [Fact]
    public async Task RunAsync_AppRefusesWhileConnected_SaysSoAndStopsTrying()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new AppMessage.Refused(RefusalReason.NotAMessage, Contract.ProtocolVersion), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));
        _outcomes.Enqueue(() => throw new InvalidOperationException("tried again after a refusal"));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.Equal(new TurnedAway(RefusalReason.NotAMessage, Contract.ProtocolVersion), state.Value));
        Assert.Throws<ObjectDisposedException>(() => stream.Position);
    }

    [Fact]
    public async Task RunAsync_TheUisMessageFromTheApp_TurnsAwayAsNoMessage()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new UiMessage.SetCallouts(On: true), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));
        _outcomes.Enqueue(() => throw new InvalidOperationException("tried again after a refusal"));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.Equal(new TurnedAway(RefusalReason.NotAMessage, null), state.Value));
    }

    [Theory]
    [InlineData(RefusalReason.VersionDiffers, 6, "it speaks protocol 6, and this window {0}")]
    [InlineData(RefusalReason.VersionDiffers, null, "it speaks another protocol than this window's {0}")]
    [InlineData(RefusalReason.NoHelloInTime, 5, "it had no hello from this window in time")]
    [InlineData(RefusalReason.FirstMessageNotHello, null, "a first message was no hello")]
    [InlineData(RefusalReason.LengthOutsideBound, 5, "a message's length was outside the bound")]
    [InlineData(RefusalReason.NotAMessage, null, "a message was not understood")]
    [InlineData(RefusalReason.AnotherAccountsPipe, null, "its pipe belongs to another account")]
    public void TurnedAway_EachReason_IsPutIntoWords(RefusalReason reason, int? appVersion, string words)
    {
        var expected = string.Format(CultureInfo.InvariantCulture, words, Contract.ProtocolVersion);

        Assert.Equal($"This window can't work with the background app: {expected}.", new LinkState(new TurnedAway(reason, appVersion)).Text);
    }

    [Fact]
    public async Task RunAsync_AppSendsTheSettings_RaisesEachInOrder()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), TestContext.Current.CancellationToken);
        await PipeFraming.WriteAsync(stream, new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));

        await Link().RunAsync(_stop.Token);

        Assert.Equal([new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false)], _settings);
    }

    [Fact]
    public async Task RunAsync_AppAsksTheUiToClose_RaisesCloseAsked()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new AppMessage.CloseUi(), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));
        var link = Link();
        var asked = 0;
        link.CloseAsked += () => asked++;

        await link.RunAsync(_stop.Token);

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task RunAsync_AppSendsTheSetupAndAPage_RaisesEach()
    {
        var state = new AppMessage.SetupState(Seen: false, GameTelemetry: false, VoiceFiles: true, PushToTalk: false, AnthropicKey: false, GameData: false, Overlay: false);
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, state, TestContext.Current.CancellationToken);
        await PipeFraming.WriteAsync(stream, new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.PushToTalk), TestContext.Current.CancellationToken);
        await PipeFraming.WriteAsync(stream, new AppMessage.GameFolderRefused(GameFolderProblem.NotOnThisPc), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));
        var link = Link();
        var states = new List<AppMessage.SetupState>();
        var pages = new List<AppMessage.ShowPage>();
        var problems = new List<GameFolderProblem>();
        link.SetupChanged += states.Add;
        link.PageAsked += pages.Add;
        link.GameFolderRefused += problems.Add;

        await link.RunAsync(_stop.Token);

        Assert.Equal([state], states);
        Assert.Equal([new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.PushToTalk)], pages);
        Assert.Equal([GameFolderProblem.NotOnThisPc], problems);
    }

    [Fact]
    public async Task RunAsync_AppAsksForTheSettingsBehind_RaisesIt()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new AppMessage.ShowSettingsBehind(), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));
        var link = Link();
        var asked = 0;
        link.SettingsAskedBehind += () => asked++;

        await link.RunAsync(_stop.Token);

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task RunAsync_AppSendsTheActions_RaisesEach()
    {
        AppMessage[] sent =
        [
            new AppMessage.ActionStarted(1, ActionKind.Downloads),
            new AppMessage.ActionProgress(1, new ActionStep.Share(0.5)),
            new AppMessage.ActionEnded(1, ActionKind.Downloads, ActionOutcome.Done),
            new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.AnotherRuns),
        ];
        var stream = new MemoryStream();
        foreach (var message in sent)
        {
            await PipeFraming.WriteAsync(stream, message, TestContext.Current.CancellationToken);
        }

        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(stream)));
        var link = Link();
        var raised = new List<AppMessage>();
        link.ActionChanged += raised.Add;

        await link.RunAsync(_stop.Token);

        Assert.Equal(sent, raised);
    }

    [Fact]
    public async Task SendAsync_Connected_WritesTheMessage()
    {
        // A connection the app holds open until the test has sent, then closes.
        var app = new HeldStream();
        _outcomes.Enqueue(() => new HandshakeOpened(new UiEnd(app)));
        var link = Link();
        link.Changed += state =>
        {
            if (state.Value is Connected)
            {
                _ = Task.Run(async () =>
                {
                    await link.SendAsync(new UiMessage.SetCallouts(On: false), TestContext.Current.CancellationToken);
                    app.HangUp();
                });
            }
        };

        await link.RunAsync(_stop.Token);

        app.Written.Position = 0;
        Assert.Equal(new UiMessage.SetCallouts(false), await PipeFraming.ReadUiMessageAsync(app.Written, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SendAsync_NotConnected_DoesNothing()
    {
        var link = Link();

        var sent = await link.SendAsync(new UiMessage.SetCallouts(On: true), TestContext.Current.CancellationToken);

        Assert.False(sent);
        Assert.IsType<Reaching>(link.State.Value);
    }

    /// <summary>
    /// A link whose handshakes are the queued outcomes, in turn, with no wait between them; once they are used up, the
    /// test's token is cancelled, which ends the run.
    /// </summary>
    private BackgroundLink Link()
    {
        var link = new BackgroundLink(
            _ =>
            {
                if (_outcomes.Count == 0)
                {
                    _stop.Cancel();
                    return Task.FromResult<PipeHandshake>(new HandshakeUnreached());
                }

                return Task.FromResult(_outcomes.Dequeue()());
            },
            TimeSpan.Zero);
        link.Changed += _states.Add;
        link.SettingsChanged += _settings.Add;
        return link;
    }

    /// <summary>
    /// The app's end of a connection: a read waits until <see cref="HangUp"/>, then finds the pipe closed, and what the
    /// link writes is kept in <see cref="Written"/>, which outlives the link's dispose of the stream.
    /// </summary>
    private sealed class HeldStream : Stream
    {
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public MemoryStream Written { get; } = new();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public void HangUp() => _closed.TrySetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await _closed.Task.WaitAsync(cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            Written.WriteAsync(buffer, cancellationToken);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Written.WriteAsync(buffer, offset, count, cancellationToken);

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
