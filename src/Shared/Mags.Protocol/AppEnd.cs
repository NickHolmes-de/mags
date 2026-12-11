namespace Mags.Protocol;

/// <summary>The client's hello was answered, and the connection is open.</summary>
public sealed record ClientOpened;

/// <summary>
/// The client was refused, and was sent the <paramref name="Reason"/>, with its protocol
/// <paramref name="ClientVersion"/> when its hello was of another version.
/// </summary>
public sealed record ClientRefused(RefusalReason Reason, int? ClientVersion);

/// <summary>The client closed the pipe, or it failed, before its hello was answered.</summary>
public sealed record ClientGone;

/// <summary>What became of a client's handshake at the app's end (docs/app-pipe.md "The Handshake").</summary>
public union ClientHandshake(ClientOpened, ClientRefused, ClientGone);

/// <summary>
/// The background app's end of a connection to the UI (docs/app-pipe.md): it reads what the UI sends and
/// writes what the app sends, so that a message sent the wrong way doesn't compile, and keeps two writes from ever
/// interleaving. It makes the server's half of the handshake and refuses a client, logging nothing. It does not own
/// the stream, since the server keeps its one pipe instance across clients: disposing it leaves the stream open.
/// </summary>
public sealed class AppEnd : IDisposable
{
    /// <summary>How long a client refused is given to read the reason and close, before the server closes its end.</summary>
    public static readonly TimeSpan RefusedWait = TimeSpan.FromSeconds(1);

    private readonly Stream _stream;

    // One write at a time, so that two frames never interleave.
    private readonly SemaphoreSlim _writing = new(1, 1);

    /// <summary>
    /// The app's end of the connection on <paramref name="stream"/>, which the caller keeps and closes. Public, unlike
    /// <see cref="UiEnd"/>'s, since the server is in <c>Mags.Core</c> and no project but the tests sees this one's
    /// internals (docs/app-wiring.md "The Projects").
    /// </summary>
    public AppEnd(Stream stream) => _stream = stream;

    /// <summary>Reads the next message the UI sent; null when it closed the pipe before a new message began.</summary>
    /// <exception cref="PipeProtocolException">The message breaks the protocol.</exception>
    /// <exception cref="IOException">The pipe failed or closed within a message.</exception>
    public Task<UiMessage?> ReadAsync(CancellationToken cancellationToken) =>
        PipeFraming.ReadUiMessageAsync(_stream, cancellationToken);

    /// <summary>Writes <paramref name="message"/> as one frame, after any write already under way.</summary>
    /// <exception cref="PipeProtocolException">The message is over the bound, so that it is never sent.</exception>
    /// <exception cref="IOException">The pipe failed.</exception>
    public async Task WriteAsync(AppMessage message, CancellationToken cancellationToken)
    {
        await _writing.WaitAsync(cancellationToken);
        try
        {
            await PipeFraming.WriteAsync(_stream, message, cancellationToken);
        }
        finally
        {
            _writing.Release();
        }
    }

    /// <summary>
    /// The server's half of the handshake: takes the client's hello within <paramref name="helloWait"/> and answers a
    /// hello of this build's version with the app's own, or refuses the client with the reason. The client speaks
    /// first, so that the app sends nothing before a hello.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The stream was closed.</exception>
    public async Task<ClientHandshake> AnswerHelloAsync(TimeSpan helloWait, CancellationToken cancellationToken)
    {
        UiMessage? first;
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(helloWait);
            first = await ReadAsync(wait.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return await RefusedAsync(RefusalReason.NoHelloInTime, null, cancellationToken);
        }
        catch (PipeProtocolException e)
        {
            return await RefusedAsync(e.Reason, null, cancellationToken);
        }
        catch (IOException)
        {
            return new ClientGone();
        }

        if (first is null)
        {
            return new ClientGone();
        }

        // A switch expression, so that a message added to UiMessage is placed here too.
        int? version = first switch
        {
            UiMessage.Hello { Version: var spoken } => spoken,
            UiMessage.SetCallouts or UiMessage.SetupSeen or UiMessage.SetStartWithWindows or UiMessage.SetOverlay or UiMessage.SetGameFolder
                or UiMessage.CancelAction or UiMessage.WindowClosed or UiMessage.OfferDownloads or UiMessage.StartDownloads or UiMessage.PickButton or UiMessage.ClearButton
                or UiMessage.SetMuteKey or UiMessage.SendMuteKey or UiMessage.TestMuteKey or UiMessage.SetDebriefs or UiMessage.SetRemarks or UiMessage.SetSilentMode
                or UiMessage.SetPlaybackDevice or UiMessage.SetMicrophone or UiMessage.MakeClips or UiMessage.TestSpeech or UiMessage.KeyChanged
                or UiMessage.UpdateGameData or UiMessage.ListPhrases or UiMessage.SetOverlayHotkey or UiMessage.TryVoiceAgain or UiMessage.SwitchOnTelemetry
                or UiMessage.ListConversation or UiMessage.AskTyped or UiMessage.SetPanel or UiMessage.AskReport or UiMessage.ListUnplaced or UiMessage.SetLabel
                or UiMessage.HotkeyOutcome or UiMessage.ListNotes or UiMessage.EraseNote or UiMessage.EraseAllNotes => null,
        };
        if (version is not { } clientVersion)
        {
            return await RefusedAsync(RefusalReason.FirstMessageNotHello, null, cancellationToken);
        }

        if (clientVersion != Contract.ProtocolVersion)
        {
            return await RefusedAsync(RefusalReason.VersionDiffers, clientVersion, cancellationToken);
        }

        try
        {
            await WriteAsync(new AppMessage.Hello(Contract.ProtocolVersion), cancellationToken);
        }
        catch (IOException)
        {
            return new ClientGone();
        }

        return new ClientOpened();
    }

    /// <summary>
    /// Sends a refusal of <paramref name="reason"/>, with the app's version, then gives the client up to
    /// <see cref="RefusedWait"/> to read it and close, so that closing this end does not discard the reason unread.
    /// A client that is gone, or that does not close in time, ends it all the same.
    /// </summary>
    public async Task RefuseAsync(RefusalReason reason, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wait.CancelAfter(RefusedWait);
        try
        {
            await WriteAsync(new AppMessage.Refused(reason, Contract.ProtocolVersion), wait.Token);
            var buffer = new byte[256];
            while (await _stream.ReadAsync(buffer, wait.Token) > 0)
            {
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client did not close in time, or is gone already.
        }
    }

    /// <summary>Gives up the write lock, once no write is under way or waiting; the stream stays open.</summary>
    public void Dispose() => _writing.Dispose();

    private async Task<ClientHandshake> RefusedAsync(RefusalReason reason, int? clientVersion, CancellationToken cancellationToken)
    {
        await RefuseAsync(reason, cancellationToken);
        return new ClientRefused(reason, clientVersion);
    }
}
