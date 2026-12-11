using System.IO.Pipes;

namespace Mags.Protocol;

/// <summary>The handshake was made: <paramref name="End"/> is the open connection, which the caller disposes.</summary>
public sealed record HandshakeOpened(UiEnd End);

/// <summary>
/// No background app answered: none is running, another client holds its one connection, it closed the pipe without a
/// word, or its answer did not come in time. Each may pass, so the caller may try again.
/// </summary>
public sealed record HandshakeUnreached;

/// <summary>
/// The background app, or a pipe of its name, refused the connection, with the <paramref name="Reason"/>, which the UI
/// puts into words, and the app's protocol <paramref name="AppVersion"/> where it is known: from its hello or its
/// refusal.
/// </summary>
public sealed record HandshakeRefused(RefusalReason Reason, int? AppVersion);

/// <summary>What became of a client's handshake (docs/app-pipe.md "The Handshake").</summary>
public union PipeHandshake(HandshakeOpened, HandshakeUnreached, HandshakeRefused);

/// <summary>
/// The client's half of the handshake (ADR 0043, docs/app-pipe.md "The Handshake"): it opens the background app's pipe,
/// refusing one another account made, and makes the version handshake through a <see cref="UiEnd"/>, speaking first.
/// </summary>
/// <param name="name">The pipe's name; <see cref="Contract.PipeName"/> unless a test gives another.</param>
/// <param name="connectWait">How long to wait for the pipe to accept the client; <see cref="ConnectWait"/> unless a test gives another.</param>
/// <param name="answerWait">How long to wait for the app's answer to the hello; <see cref="AnswerWait"/> unless a test gives another.</param>
public sealed class PipeClient(string name, TimeSpan? connectWait = null, TimeSpan? answerWait = null)
{
    /// <summary>How long a client waits for the pipe to accept it.</summary>
    public static readonly TimeSpan ConnectWait = TimeSpan.FromSeconds(1);

    /// <summary>How long a client waits for the app's answer to its hello.</summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _connectWait = connectWait ?? ConnectWait;
    private readonly TimeSpan _answerWait = answerWait ?? AnswerWait;

    /// <summary>
    /// Opens the pipe and makes the handshake. The end of a <see cref="HandshakeOpened"/> is the caller's; every
    /// other outcome leaves nothing open.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<PipeHandshake> ConnectAsync(CancellationToken cancellationToken)
    {
        // CurrentUserOnly refuses a pipe whose owner is not this process's account, so that another account's process
        // can't stand in for the app.
        var stream = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var end = new UiEnd(stream);
        PipeHandshake outcome = new HandshakeUnreached();
        try
        {
            await stream.ConnectAsync(_connectWait, cancellationToken);
            await end.WriteAsync(new UiMessage.Hello(Contract.ProtocolVersion), cancellationToken);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(_answerWait);
            outcome = await end.ReadAsync(wait.Token) switch
            {
                AppMessage.Hello { Version: Contract.ProtocolVersion } => new HandshakeOpened(end),
                AppMessage.Hello { Version: var other } => new HandshakeRefused(RefusalReason.VersionDiffers, other),
                AppMessage.Refused { Reason: var reason, Version: var version } => new HandshakeRefused(reason, version),
                AppMessage.SettingsState or AppMessage.AppState or AppMessage.OverlayState or AppMessage.OverlayHotkeyPressed or AppMessage.CloseUi
                    or AppMessage.SetupState or AppMessage.ShowPage or AppMessage.ShowSettingsBehind or AppMessage.GameFolderRefused or AppMessage.ActionStarted
                    or AppMessage.ActionProgress or AppMessage.ActionEnded or AppMessage.ActionRefused or AppMessage.DownloadOffer or AppMessage.ButtonHeard
                    or AppMessage.MuteKeys or AppMessage.PlaybackDevices or AppMessage.Microphones or AppMessage.GameDataState or AppMessage.Phrases
                    or AppMessage.OverlayHotkeyState or AppMessage.TelemetryState or AppMessage.VoiceState or AppMessage.TelemetryAdded
                    or AppMessage.VoiceStage or AppMessage.ConversationLine or AppMessage.Conversation or AppMessage.PanelsState
                    or AppMessage.HydrogenReading or AppMessage.TripFuelReading or AppMessage.EarningsReading or AppMessage.ShowReport
                    or AppMessage.ReportPeriods or AppMessage.ReportPage or AppMessage.UnplacedEntries or AppMessage.MagsNotes =>
                    new HandshakeRefused(RefusalReason.FirstMessageNotHello, null),
                null => new HandshakeUnreached(),
            };
        }
        catch (PipeProtocolException e)
        {
            outcome = new HandshakeRefused(e.Reason, null);
        }
        catch (UnauthorizedAccessException)
        {
            outcome = new HandshakeRefused(RefusalReason.AnotherAccountsPipe, null);
        }
        catch (Exception e) when (e is TimeoutException or IOException or ObjectDisposedException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // No pipe of the name, its one connection held, the pipe closed within the handshake, or no answer in
            // time: each may pass, so the caller may try again.
        }
        finally
        {
            if (outcome is not HandshakeOpened)
            {
                await end.DisposeAsync();
            }
        }

        // A cancellation that surfaced as the pipe failing is still a cancellation.
        if (outcome is not HandshakeOpened)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return outcome;
    }
}
