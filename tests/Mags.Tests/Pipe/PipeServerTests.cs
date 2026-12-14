using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Pipes;
using Mags.Logging;
using Mags.Pipe;
using Mags.Protocol;

namespace Mags.Tests.Pipe;

public sealed class PipeServerTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly LogText _logText = new();
    private readonly AppLog _log;
    private readonly string _name = $"Mags.Tests.{Guid.NewGuid():N}";
    private readonly ConcurrentQueue<string> _events = new();
    private readonly PipeServer _server;

    public PipeServerTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);

        // Items run at once, in the order posted, as the dispatcher would run them.
        _server = new PipeServer(_name, item => item(), _log, helloWait: TimeSpan.FromMilliseconds(500));
        _server.Connected += () => _events.Enqueue("connected");
        _server.Disconnected += () => _events.Enqueue("disconnected");
        _server.Received += message => _events.Enqueue($"received {message.GetType().Name}");
    }

    public void Dispose()
    {
        _server.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_HelloOfThisVersion_AnswersHelloAndConnects()
    {
        _server.Start();
        await using var client = await ConnectAsync();

        await PipeFraming.WriteAsync(client, new UiMessage.Hello(Contract.ProtocolVersion), Token);
        var answer = await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);

        Assert.Equal(new AppMessage.Hello(Contract.ProtocolVersion), answer);
        await Eventually(() => _events.Contains("connected"));
        Assert.Contains("The UI connected", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_HelloOfAnotherVersion_RefusesWithReasonAndCloses()
    {
        _server.Start();
        await using var client = await ConnectAsync();

        await PipeFraming.WriteAsync(client, new UiMessage.Hello(Contract.ProtocolVersion + 1), Token);
        var answer = await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.VersionDiffers, Contract.ProtocolVersion), answer);
        client.Dispose();
        await Eventually(() => _logText.ToString().Contains($"The pipe refused a client of protocol {Contract.ProtocolVersion + 1}, since the app speaks {Contract.ProtocolVersion}", StringComparison.Ordinal));
        Assert.DoesNotContain("connected", _events);
    }

    [Fact]
    public async Task Start_MessageOverTheBound_RefusesAndDisconnects()
    {
        _server.Start();
        await using var client = await HandshakeAsync();

        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, PipeFraming.MaxLength + 1);
        await client.WriteAsync(prefix, Token);
        await client.FlushAsync(Token);
        var answer = await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.LengthOutsideBound, Contract.ProtocolVersion), answer);
        client.Dispose();
        await Eventually(() => _events.Contains("disconnected"));
        Assert.Contains("The pipe refused a message: The message's length is outside the bound", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_TheAppsMessageFromTheClient_RefusesAsNoMessage()
    {
        _server.Start();
        await using var client = await HandshakeAsync();

        await PipeFraming.WriteAsync(client, new AppMessage.CloseUi(), Token);
        var answer = await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.NotAMessage, Contract.ProtocolVersion), answer);
        Assert.DoesNotContain(_events, e => e.StartsWith("received", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Start_FirstMessageNotHello_Refuses()
    {
        _server.Start();
        await using var client = await ConnectAsync();

        await PipeFraming.WriteAsync(client, new UiMessage.SetCallouts(On: true), Token);
        var answer = await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.FirstMessageNotHello, Contract.ProtocolVersion), answer);
    }

    [Fact]
    public async Task Start_NoHelloInTime_Refuses()
    {
        _server.Start();
        await using var client = await ConnectAsync();

        var answer = await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.NoHelloInTime, Contract.ProtocolVersion), answer);
    }

    [Fact]
    public async Task Start_MessageAfterHello_PostsIt()
    {
        _server.Start();
        await using var client = await HandshakeAsync();

        await PipeFraming.WriteAsync(client, new UiMessage.Hello(Contract.ProtocolVersion), Token);

        await Eventually(() => _events.Contains("received Hello"));
    }

    [Fact]
    public async Task Start_MessagesFasterThanHandled_PostsOneAtATime()
    {
        // A dispatcher that holds its items until the test runs them.
        var held = new ConcurrentQueue<Action>();
        var received = 0;
        using var server = new PipeServer($"{_name}.held", held.Enqueue, _log);
        server.Received += _ => Interlocked.Increment(ref received);
        server.Start();
        await using var client = new NamedPipeClientStream(".", $"{_name}.held", PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(Wait, Token);
        await PipeFraming.WriteAsync(client, new UiMessage.Hello(Contract.ProtocolVersion), Token);
        await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token);
        await Eventually(() => held.TryDequeue(out var connected) && Run(connected));

        // The pipe has no buffer of its own, so each write waits until the app reads it: the writes run beside the test.
        var writes = Task.Run(
            async () =>
            {
                for (var i = 0; i < 3; i++)
                {
                    await PipeFraming.WriteAsync(client, new UiMessage.Hello(Contract.ProtocolVersion), Token);
                }
            },
            Token);

        await Eventually(() => !held.IsEmpty);
        await Task.Delay(100, Token);
        Assert.Single(held);

        for (var i = 1; i <= 3; i++)
        {
            await Eventually(() => held.TryDequeue(out var item) && Run(item));
            Assert.Equal(i, received);
        }

        await writes.WaitAsync(Wait, Token);
    }

    [Fact]
    public async Task Start_ClientConnectedAndGone_DisconnectsAndServesTheNext()
    {
        _server.Start();
        var first = await HandshakeAsync();
        await first.DisposeAsync();
        await Eventually(() => _events.Contains("disconnected"));

        await using var second = await HandshakeAsync();

        await Eventually(() => _events.Count(e => e == "connected") == 2);
        Assert.Contains("The UI left", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WaitForClientAsync_ClientClosedBeforeTheWait_FreesTheInstanceForTheNext()
    {
        await using var stream = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var gone = await ConnectAsync();
        await gone.DisposeAsync();

        var first = await PipeServer.WaitForClientAsync(stream, Token);

        var waiting = PipeServer.WaitForClientAsync(stream, Token);
        await using var next = await ConnectAsync();
        Assert.False(first);
        Assert.True(await waiting.WaitAsync(Wait, Token));
    }

    [Fact]
    public void Start_NameAlreadyServed_Throws()
    {
        _server.Start();
        using var second = new PipeServer(_name, item => item(), _log);

        var thrown = Record.Exception(second.Start);

        Assert.True(thrown is UnauthorizedAccessException or IOException, $"Threw {thrown?.GetType().Name ?? "nothing"}.");
    }

    [Fact]
    public void Start_NameMadeFirstWithInstancesFree_Throws()
    {
        // A process that made the pipe first with room for more instances, as one standing in for the app would.
        using var other = new NamedPipeServerStream(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances);

        Assert.Throws<UnauthorizedAccessException>(_server.Start);
    }

    [Fact]
    public async Task Send_ClientConnected_WritesEachInOrder()
    {
        _server.Start();
        await using var client = await HandshakeAsync();
        await Eventually(() => _events.Contains("connected"));

        _server.Send(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));
        _server.Send(new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));

        Assert.Equal(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token));
        Assert.Equal(new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token));
    }

    [Fact]
    public async Task Send_NoClient_DoesNothing()
    {
        _server.Start();
        _server.Send(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));

        // A client that connects after it gets nothing of what was sent before.
        await using var client = await HandshakeAsync();
        await Eventually(() => _events.Contains("connected"));
        _server.Send(new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));

        Assert.Equal(new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token));
    }

    [Fact]
    public async Task Send_ClientReadsNothing_DropsItAndServesTheNext()
    {
        _server.Start();
        await using var first = await HandshakeAsync();
        await Eventually(() => _events.Contains("connected"));

        // The pipe's buffer takes some before the outbox fills.
        await Eventually(() =>
        {
            _server.Send(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));
            return _logText.ToString().Contains("The pipe dropped its client, since it read nothing of what was sent", StringComparison.Ordinal);
        });

        await Eventually(() => _events.Contains("disconnected"));
        await using var second = await HandshakeAsync();
        await Eventually(() => _events.Count(e => e == "connected") == 2);
    }

    [Fact]
    public async Task Stop_ClientConnected_ClosesThePipeAndEndsTheLoop()
    {
        _server.Start();
        await using var client = await HandshakeAsync();

        _server.Stop();

        await _server.Running.WaitAsync(Wait, Token);
        Assert.Null(await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token));
    }

    private async Task<NamedPipeClientStream> ConnectAsync()
    {
        var client = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(Wait, Token);
        return client;
    }

    private async Task<NamedPipeClientStream> HandshakeAsync()
    {
        var client = await ConnectAsync();
        await PipeFraming.WriteAsync(client, new UiMessage.Hello(Contract.ProtocolVersion), Token);
        Assert.Equal(new AppMessage.Hello(Contract.ProtocolVersion), await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token));
        return client;
    }

    private static bool Run(Action item)
    {
        item();
        return true;
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition was not met in 10 seconds.");
            await Task.Delay(10, Token);
        }
    }
}
