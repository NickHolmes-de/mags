using Mags.Protocol;

namespace MagsUI.Link;

/// <summary>
/// The UI's connection to the background app (docs/app-ui.md "The Link to the Background App"): it makes the handshake, holds the
/// connection while the app answers, and tries again while none is running, so that the window connects once the app
/// starts. A refusal ends it, since a build that differs stays different. Each change of state is raised once, on the
/// loop's thread, through <see cref="Changed"/>, and each state of the settings the app sends through
/// <see cref="SettingsChanged"/>; what the window changes goes to the app through <see cref="SendAsync"/>.
/// </summary>
/// <param name="connect">Opens the pipe and makes the handshake, as <see cref="PipeClient.ConnectAsync"/> does.</param>
/// <param name="retry">How long to wait before trying again; <see cref="RetryWait"/> unless a test gives another.</param>
internal sealed class BackgroundLink(Func<CancellationToken, Task<PipeHandshake>> connect, TimeSpan? retry = null)
{
    /// <summary>How long the link waits before it tries to reach the app again.</summary>
    public static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(2);

    private readonly TimeSpan _retry = retry ?? RetryWait;

    // The open connection, set on the loop's thread and read by Send on the UI thread. The end keeps two writes from
    // interleaving.
    private volatile UiEnd? _end;

    /// <summary>Raised on the loop's thread at each change of state.</summary>
    public event Action<LinkState>? Changed;

    /// <summary>Raised on the loop's thread with each state of the settings the app sends.</summary>
    public event Action<AppMessage.SettingsState>? SettingsChanged;

    /// <summary>Raised on the loop's thread with each state of the app it sends, for the overlay's reading.</summary>
    public event Action<AppMessage.AppState>? AppStateChanged;

    /// <summary>Raised on the loop's thread each time the app sends the overlay's switch and the game it follows.</summary>
    public event Action<AppMessage.OverlayState>? OverlayChanged;

    /// <summary>Raised on the loop's thread with the whole history of the conversation, as the app answers its asking.</summary>
    public event Action<AppMessage.Conversation>? ConversationListed;

    /// <summary>Raised on the loop's thread with the overlay panels' entries as the app holds them.</summary>
    public event Action<AppMessage.PanelsState>? PanelsChanged;

    /// <summary>Raised on the loop's thread at each press of the overlay's hotkey the app passes on.</summary>
    public event Action? OverlayHotkeyPressed;

    /// <summary>Raised on the loop's thread when the app asks the UI to close, as before it applies an update.</summary>
    public event Action? CloseAsked;

    /// <summary>Raised on the loop's thread with each state of the setup the app sends, for the overview.</summary>
    public event Action<AppMessage.SetupState>? SetupChanged;

    /// <summary>Raised on the loop's thread when the app asks the window to show a page, at its section where one is named.</summary>
    public event Action<AppMessage.ShowPage>? PageAsked;

    /// <summary>
    /// Raised on the loop's thread when the app asks the window to open without being activated, since the game has
    /// the focus (GAME-20).
    /// </summary>
    public event Action? SettingsAskedBehind;

    /// <summary>Raised on the loop's thread when the app did not keep the game's folder picked, with why.</summary>
    public event Action<GameFolderProblem>? GameFolderRefused;

    /// <summary>
    /// Raised on the loop's thread with each message about the window's actions: <c>actionStarted</c>,
    /// <c>actionProgress</c>, <c>actionEnded</c> and <c>actionRefused</c>.
    /// </summary>
    public event Action<AppMessage>? ActionChanged;

    /// <summary>Raised on the loop's thread with each offer of voice's downloads the app sends.</summary>
    public event Action<AppMessage.DownloadOffer>? DownloadOffered;

    /// <summary>Raised on the loop's thread with the press a pick of a push-to-talk button took, whose name the page shows.</summary>
    public event Action<AppMessage.ButtonHeard>? ButtonHeard;

    /// <summary>Raised on the loop's thread with the mute key and the keys it may be, as the app sends them.</summary>
    public event Action<AppMessage.MuteKeys>? MuteKeysChanged;

    /// <summary>Raised on the loop's thread with the playback devices and the one picked, as the app sends them.</summary>
    public event Action<AppMessage.PlaybackDevices>? PlaybackDevicesChanged;

    /// <summary>Raised on the loop's thread with the microphones and the one picked, as the app sends them.</summary>
    public event Action<AppMessage.Microphones>? MicrophonesChanged;

    /// <summary>Raised on the loop's thread with the store of places' state, as the app sends it.</summary>
    public event Action<AppMessage.GameDataState>? GameDataChanged;

    /// <summary>Raised on the loop's thread with the fixed phrases whose action has no key, as the app sends them.</summary>
    public event Action<AppMessage.Phrases>? PhrasesChanged;

    /// <summary>Raised on the loop's thread with Mags's notes on the player, as the app sends them.</summary>
    public event Action<AppMessage.MagsNotes>? NotesChanged;

    /// <summary>Raised on the loop's thread with the overlay's hotkey's state, as the app sends it.</summary>
    public event Action<AppMessage.OverlayHotkeyState>? OverlayHotkeyChanged;

    /// <summary>Raised on the loop's thread with the telemetry service's state and what the build offers, as the app sends them.</summary>
    public event Action<AppMessage.TelemetryState>? TelemetryChanged;

    /// <summary>Raised on the loop's thread with what "Switch on" added, before its action's end.</summary>
    public event Action<AppMessage.TelemetryAdded>? TelemetryAdded;

    /// <summary>Raised on the loop's thread with the voice panel's stage, as the app sends it.</summary>
    public event Action<VoicePanelStage>? VoiceStageChanged;

    /// <summary>Raised on the loop's thread with a line of the conversation, as the app sends it.</summary>
    public event Action<AppMessage.ConversationLine>? ConversationLineAdded;

    /// <summary>Raised on the loop's thread with the hydrogen panel's reading, as the app sends it.</summary>
    public event Action<AppMessage.HydrogenReading>? HydrogenReadingChanged;

    /// <summary>Raised on the loop's thread with the trip fuel panel's reading, as the app sends it.</summary>
    public event Action<AppMessage.TripFuelReading>? TripFuelReadingChanged;

    /// <summary>Raised on the loop's thread with the earnings panel's reading, as the app sends it.</summary>
    public event Action<AppMessage.EarningsReading>? EarningsReadingChanged;

    /// <summary>Raised on the loop's thread as the app asks for the report window, as the tray's "Report" and "Label entries" do.</summary>
    public event Action<AppMessage.ShowReport>? ReportAsked;

    /// <summary>Raised on the loop's thread with the months the report offers, a page of it, or the unplaced entries, as the app sends them.</summary>
    public event Action<AppMessage>? ReportReceived;

    /// <summary>Raised on the loop's thread with voice's state, as the app sends it.</summary>
    public event Action<AppMessage.VoiceState>? VoiceChanged;

    /// <summary>The state last raised.</summary>
    public LinkState State { get; private set; } = new Reaching();

    /// <summary>The link to the background app's pipe.</summary>
    public static BackgroundLink ForTheBackgroundApp() => new(new PipeClient(Contract.PipeName).ConnectAsync);

    /// <summary>
    /// Reaches the app and holds the connection until <paramref name="cancellationToken"/> is cancelled or the app
    /// refuses the window.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    switch (await connect(cancellationToken))
                    {
                        case HandshakeOpened { End: var end }:
                            await using (end)
                            {
                                // The end is set first, so that a send the window makes once it shows the connection
                                // reaches the app.
                                _end = end;
                                TurnedAway? turnedAway;
                                try
                                {
                                    Set(new Connected());
                                    turnedAway = await HoldAsync(end, cancellationToken);
                                }
                                finally
                                {
                                    _end = null;
                                }

                                if (turnedAway is not null)
                                {
                                    Set(turnedAway);
                                    return;
                                }
                            }

                            Set(new NotRunning());
                            break;
                        case HandshakeRefused { Reason: var reason, AppVersion: var version }:
                            Set(new TurnedAway(reason, version));
                            return;
                        case HandshakeUnreached:
                            Set(new NotRunning());
                            break;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // A failure the pipe's own handling did not foresee ends this connection like the app going, so
                    // that the window never shows a connection that is gone, and the link tries again.
                    Set(new NotRunning());
                }

                await Task.Delay(_retry, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The window closed.
        }
    }

    /// <summary>
    /// Sends <paramref name="message"/> to the app, when connected; may be called on any thread, and never throws.
    /// False when it was dropped, since no app is connected; a write that fails is left to the reading loop, which sees
    /// the app go.
    /// </summary>
    public async Task<bool> SendAsync(UiMessage message, CancellationToken cancellationToken)
    {
        if (_end is not { } end)
        {
            return false;
        }

        try
        {
            await end.WriteAsync(message, cancellationToken);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or PipeProtocolException)
        {
            // The app is gone, or the window closed.
        }

        return true;
    }

    /// <summary>
    /// Reads what the app sends until it goes; the window turned away when the app refused it or broke the protocol,
    /// and null when it closed the pipe.
    /// </summary>
    private async Task<TurnedAway?> HoldAsync(UiEnd end, CancellationToken cancellationToken)
    {
        try
        {
            while (await end.ReadAsync(cancellationToken) is { } message)
            {
                // A switch expression, so that a message added to AppMessage and not handled here fails the build.
                var turnedAway = message switch
                {
                    AppMessage.Refused { Reason: var reason, Version: var version } => new TurnedAway(reason, version),
                    AppMessage.SettingsState state => Raised(SettingsChanged, state),
                    AppMessage.AppState state => Raised(AppStateChanged, state),
                    AppMessage.OverlayState state => Raised(OverlayChanged, state),
                    AppMessage.OverlayHotkeyPressed => Raised(OverlayHotkeyPressed),
                    AppMessage.CloseUi => Raised(CloseAsked),
                    AppMessage.SetupState state => Raised(SetupChanged, state),
                    AppMessage.ShowPage page => Raised(PageAsked, page),
                    AppMessage.ShowSettingsBehind => Raised(SettingsAskedBehind),
                    AppMessage.GameFolderRefused { Problem: var problem } => Raised(GameFolderRefused, problem),
                    AppMessage.ActionStarted or AppMessage.ActionProgress or AppMessage.ActionEnded or AppMessage.ActionRefused => Raised(ActionChanged, message),
                    AppMessage.DownloadOffer offer => Raised(DownloadOffered, offer),
                    AppMessage.ButtonHeard heard => Raised(ButtonHeard, heard),
                    AppMessage.MuteKeys keys => Raised(MuteKeysChanged, keys),
                    AppMessage.PlaybackDevices devices => Raised(PlaybackDevicesChanged, devices),
                    AppMessage.Microphones microphones => Raised(MicrophonesChanged, microphones),
                    AppMessage.GameDataState data => Raised(GameDataChanged, data),
                    AppMessage.Phrases phrases => Raised(PhrasesChanged, phrases),
                    AppMessage.MagsNotes notes => Raised(NotesChanged, notes),
                    AppMessage.OverlayHotkeyState hotkey => Raised(OverlayHotkeyChanged, hotkey),
                    AppMessage.TelemetryState telemetry => Raised(TelemetryChanged, telemetry),
                    AppMessage.VoiceState voice => Raised(VoiceChanged, voice),
                    AppMessage.TelemetryAdded added => Raised(TelemetryAdded, added),
                    AppMessage.VoiceStage { Stage: var stage } => Raised(VoiceStageChanged, stage),
                    AppMessage.ConversationLine line => Raised(ConversationLineAdded, line),
                    AppMessage.Conversation conversation => Raised(ConversationListed, conversation),
                    AppMessage.PanelsState panels => Raised(PanelsChanged, panels),
                    AppMessage.HydrogenReading hydrogen => Raised(HydrogenReadingChanged, hydrogen),
                    AppMessage.TripFuelReading trip => Raised(TripFuelReadingChanged, trip),
                    AppMessage.EarningsReading earnings => Raised(EarningsReadingChanged, earnings),
                    AppMessage.ShowReport show => Raised(ReportAsked, show),
                    AppMessage.ReportPeriods or AppMessage.ReportPage or AppMessage.UnplacedEntries => Raised(ReportReceived, message),

                    // A hello after the handshake says nothing new.
                    AppMessage.Hello => null,
                };
                if (turnedAway is not null)
                {
                    return turnedAway;
                }
            }
        }
        catch (PipeProtocolException e)
        {
            return new TurnedAway(e.Reason, null);
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or ObjectDisposedException)
        {
            // The app is gone.
        }

        return null;
    }

    /// <summary>Raises <paramref name="handler"/> with <paramref name="value"/>; null, since the window stays connected.</summary>
    private static TurnedAway? Raised<T>(Action<T>? handler, T value)
    {
        handler?.Invoke(value);
        return null;
    }

    /// <summary>Raises <paramref name="handler"/>; null, since the window stays connected.</summary>
    private static TurnedAway? Raised(Action? handler)
    {
        handler?.Invoke();
        return null;
    }

    private void Set(LinkState state)
    {
        // Two states are the same when the window shows the same sentence for them.
        if (state.Text == State.Text)
        {
            return;
        }

        State = state;
        Changed?.Invoke(state);
    }
}
