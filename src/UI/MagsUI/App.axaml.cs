using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Mags.Keys;
using Mags.Protocol;
using MagsUI.Link;
using MagsUI.Native;
using MagsUI.Overlay;
using MagsUI.Pages;
using MagsUI.Report;

namespace MagsUI;

/// <summary>
/// The UI's Avalonia application: it opens the settings window, at the page it was started with and not activated when
/// so started, unless it was started for the overlay alone, runs the link to the background app, shows each change of
/// the link's state and the setup's in the window, opens a page the app asks for, and shows or hides the overlay as
/// the app says. A window closed while the setup was not seen tells the app before the process may end. It ends once
/// neither is shown (docs/app-ui.md).
/// </summary>
internal sealed partial class App : Application
{
    private readonly StatusModel _model = new();
    private readonly SettingsModel _settings;
    private readonly StatusPanelModel _status = new();
    private readonly VoicePanelModel _voice = new(TimeProvider.System, work => Dispatcher.UIThread.Post(work));
    private readonly ConversationPanelModel _conversation = new();
    private readonly HydrogenPanelModel _hydrogen = new();
    private readonly TripFuelPanelModel _tripFuel = new();
    private readonly EarningsPanelModel _earnings = new();
    private readonly ReportModel _report = new();

    // The panels' entries as the app holds them, by panel; a panel with none is at its default place and shown.
    private Dictionary<PanelName, PanelEntry> _entries = [];
    private OverlayFollower _follower = new(startedForOverlay: false);
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private MainWindow? _window;
    private ReportWindow? _reportWindow;
    // The panels' windows, made as each is first shown (docs/overlay.md "The Panels").
    private readonly List<PanelWindow> _panels = [];

    // The watch of the front window while the overlay follows a game, the game it watches for, and the game's monitor
    // as last seen in front.
    private ForegroundWatch? _watch;
    private int? _watched;
    private nint? _gameMonitor;

    // Ticks while a watch could not be set for the game followed, so that it is tried again even when nothing else
    // redraws the overlay (docs/overlay.md "Being in Front").
    private DispatcherTimer? _watchRetry;
    private BackgroundLink? _link;

    // The interactive mode's backdrop, made as the mode first opens; whether the mode is drawn open; the foreground
    // window as it opened, made the foreground again as a press closes it (GAME-24); and the hotkey the backdrop names.
    private BackdropWindow? _backdrop;
    private bool _modeShown;
    private nint _keptFront;
    private Hotkey? _hotkey;
    private CancellationToken _token;

    // Set once the process has been told to end, so that it is told once.
    private bool _ending;

    // Set while setupSeen is being sent, so that the process does not end, cancelling the write, before the app has it.
    private bool _sendingSetupSeen;

    // The service whose key was kept or removed while no app was connected, told at the next connection; UI thread.
    private string? _keyChangeOwed;

    // The link's state as last posted to the UI thread.
    private LinkState _linkState = new Reaching();

    /// <summary>Called on the UI thread as the app exits.</summary>
    public Action? Exiting { get; init; }

    /// <summary>How the background app started the UI: for the overlay alone, or its window at a page.</summary>
    public UiStart Start { get; init; } = new(OverlayOnly: false, Page: null, Section: null, Activate: true);

    public App() => _settings = new SettingsModel(_model, new CredentialKeyStore());

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            _follower = new OverlayFollower(startedForOverlay: Start.OverlayOnly);

            // The process ends when neither the window nor the overlay is shown, not with the last window closed, since
            // the overlay is hidden rather than closed and a UI started for the overlay has no window to close.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // The link ends as the app exits; the process ends with it.
            var stop = new CancellationTokenSource();
            var link = BackgroundLink.ForTheBackgroundApp();
            _link = link;
            _token = stop.Token;
            desktop.Exit += (_, _) =>
            {
                stop.Cancel();
                stop.Dispose();
                Exiting?.Invoke();
            };

            link.Changed += state => Dispatcher.UIThread.Post(() => LinkChanged(state));
            link.SettingsChanged += settings => Dispatcher.UIThread.Post(() => _model.Show(settings));
            link.GameFolderRefused += problem => Dispatcher.UIThread.Post(() => _model.ShowGameFolderRefused(problem));
            link.AppStateChanged += state => Dispatcher.UIThread.Post(() =>
            {
                _status.Show(state);
                _settings.StatusPage.ShowActivity(state.Activity);
                ShowOverlay();
            });
            link.TelemetryChanged += state => Dispatcher.UIThread.Post(() =>
            {
                _settings.StatusPage.ShowTelemetry(state);
                _settings.GameTelemetry.Show(state);
                _status.ShowTelemetry(state);
            });
            link.TelemetryAdded += added => Dispatcher.UIThread.Post(() => _settings.GameTelemetry.ShowAdded(added));
            _settings.GameTelemetry.SwitchOnRequested += () => _ = link.SendAsync(new UiMessage.SwitchOnTelemetry(), _token);
            link.VoiceChanged += state => Dispatcher.UIThread.Post(() =>
            {
                _settings.StatusPage.ShowVoice(state);
                _status.ShowVoice(state);
            });
            _settings.StatusPage.TryVoiceAgainRequested += () => _ = link.SendAsync(new UiMessage.TryVoiceAgain(), _token);
            link.OverlayChanged += state => Dispatcher.UIThread.Post(() =>
            {
                _follower.AppSaid(state);
                ShowOverlay();
            });
            link.VoiceStageChanged += stage => Dispatcher.UIThread.Post(() => _voice.Show(stage));
            link.ConversationLineAdded += line => Dispatcher.UIThread.Post(() =>
            {
                _voice.Add(line);
                _conversation.Add(line);
            });
            link.ConversationListed += listed => Dispatcher.UIThread.Post(() => _conversation.Show(listed));
            link.PanelsChanged += panels => Dispatcher.UIThread.Post(() =>
            {
                ShowEntries(panels.Entries);

                // A panel switched may show or hide.
                ShowOverlay();
            });
            _conversation.AskRequested += question => _ = AskTypedAsync(link, question);
            _voice.ShowingChanged += ShowOverlay;
            link.HydrogenReadingChanged += reading => Dispatcher.UIThread.Post(() => _hydrogen.Show(reading));
            link.TripFuelReadingChanged += reading => Dispatcher.UIThread.Post(() => _tripFuel.Show(reading));
            _hydrogen.ShowingChanged += ShowOverlay;
            _tripFuel.ShowingChanged += ShowOverlay;
            link.EarningsReadingChanged += reading => Dispatcher.UIThread.Post(() => _earnings.Show(reading));
            link.ReportAsked += show => Dispatcher.UIThread.Post(() => OpenReport(show.Unplaced));
            link.ReportReceived += message => Dispatcher.UIThread.Post(() => _report.Show(message));
            _report.PeriodAsked += period => _ = RequestAsync(new UiMessage.AskReport(period), _report.Forget);
            _report.UnplacedAsked += () => _ = RequestAsync(new UiMessage.ListUnplaced(), _report.Forget);
            _report.Unplaced.Answered += answer => _ = RequestAsync(answer, _report.Forget);
            _earnings.ShowingChanged += ShowOverlay;
            link.OverlayHotkeyPressed += () => Dispatcher.UIThread.Post(HotkeyPressed);
            link.CloseAsked += () => Dispatcher.UIThread.Post(Close);
            link.SetupChanged += state => Dispatcher.UIThread.Post(() => _settings.ShowSetup(state));
            link.PageAsked += page => Dispatcher.UIThread.Post(() => OpenWindow(page));
            link.SettingsAskedBehind += () => Dispatcher.UIThread.Post(() => OpenWindow(activate: false));
            link.ActionChanged += message => Dispatcher.UIThread.Post(() => _settings.Actions.Show(message));
            _settings.Actions.CancelRequested += id => _ = link.SendAsync(new UiMessage.CancelAction(id), _token);
            link.DownloadOffered += offer => Dispatcher.UIThread.Post(() => _settings.VoiceFiles.Show(offer));
            _settings.VoiceFiles.OfferWanted += () => _ = link.SendAsync(new UiMessage.OfferDownloads(), _token);
            _settings.VoiceFiles.DownloadRequested += id => _ = link.SendAsync(new UiMessage.StartDownloads(id), _token);
            link.ButtonHeard += heard => Dispatcher.UIThread.Post(() => _settings.PushToTalk.ShowHeard(heard));
            _settings.PushToTalk.PickRequested += mode => _ = link.SendAsync(new UiMessage.PickButton(mode), _token);
            _settings.PushToTalk.ClearRequested += mode => _ = link.SendAsync(new UiMessage.ClearButton(mode), _token);
            link.MuteKeysChanged += keys => Dispatcher.UIThread.Post(() => _settings.VoiceChat.Show(keys));
            _settings.VoiceChat.KeyRequested += key => _ = link.SendAsync(new UiMessage.SetMuteKey(key), _token);
            _settings.VoiceChat.SendRequested += () => _ = link.SendAsync(new UiMessage.SendMuteKey(), _token);
            _settings.VoiceChat.TestRequested += () => _ = link.SendAsync(new UiMessage.TestMuteKey(), _token);
            link.PlaybackDevicesChanged += devices => Dispatcher.UIThread.Post(() => _settings.Audio.Playback.Show(devices.Devices, devices.Picked));
            link.MicrophonesChanged += devices => Dispatcher.UIThread.Post(() => _settings.Audio.Microphone.Show(devices.Devices, devices.Picked));
            _settings.Audio.MakeClipsRequested += () => _ = link.SendAsync(new UiMessage.MakeClips(), _token);
            _settings.Audio.TestSpeechRequested += () => _ = link.SendAsync(new UiMessage.TestSpeech(), _token);
            _settings.AnthropicKey.KeyChanged += service => _ = TellKeyChangedAsync(service);
            link.GameDataChanged += state => Dispatcher.UIThread.Post(() => _settings.GameData.Show(state));
            _settings.GameData.UpdateRequested += () => _ = link.SendAsync(new UiMessage.UpdateGameData(), _token);
            link.PhrasesChanged += phrases => Dispatcher.UIThread.Post(() => _settings.Phrases.Show(phrases));
            _settings.Phrases.ListWanted += () => _ = link.SendAsync(new UiMessage.ListPhrases(), _token);
            link.NotesChanged += notes => Dispatcher.UIThread.Post(() => _settings.Notes.Show(notes));
            _settings.Notes.ListWanted += () => _ = link.SendAsync(new UiMessage.ListNotes(), _token);
            _settings.Notes.EraseRequested += erase => _ = RequestAsync(erase, _settings.Notes.NotSent);
            link.OverlayHotkeyChanged += state => Dispatcher.UIThread.Post(() =>
            {
                _hotkey = state.Current;
                _settings.Overlay.Show(state);
            });
            _settings.Overlay.HotkeyRequested += hotkey => _ = RequestAsync(new UiMessage.SetOverlayHotkey(hotkey), _settings.Overlay.NotSent);
            _settings.Audio.Playback.Requested += id => _ = RequestAsync(new UiMessage.SetPlaybackDevice(id), _settings.Audio.Playback.PutBack);
            _settings.Audio.Microphone.Requested += id => _ = RequestAsync(new UiMessage.SetMicrophone(id), _settings.Audio.Microphone.PutBack);
            _model.CalloutsRequested += on => _ = RequestAsync(new UiMessage.SetCallouts(on), () => _model.PutCalloutsBack(!on));
            _model.DebriefsRequested += on => _ = RequestAsync(new UiMessage.SetDebriefs(on), () => _model.PutDebriefsBack(!on));
            _model.RemarksRequested += on => _ = RequestAsync(new UiMessage.SetRemarks(on), () => _model.PutRemarksBack(!on));
            _model.SilentModeRequested += on => _ = RequestAsync(new UiMessage.SetSilentMode(on), () => _model.PutSilentModeBack(!on));
            _model.StartWithWindowsRequested += on => _ = RequestAsync(new UiMessage.SetStartWithWindows(on), () => _model.PutStartWithWindowsBack(!on));
            _model.OverlayRequested += on => _ = RequestAsync(new UiMessage.SetOverlay(on), () => _model.PutOverlayBack(!on));
            _settings.About.LinkRequested += aboutLink => _settings.About.ShowLinkOutcome(aboutLink, AboutLinks.Open(aboutLink));
            _settings.General.GameFolderRequested += folder => _ = RequestAsync(new UiMessage.SetGameFolder(folder), _model.ShowGameFolderNotSent);
            if (Start.Report)
            {
                OpenReport(Start.Unplaced);
            }
            else if (!Start.OverlayOnly)
            {
                OpenWindow(Start.Page is { } page ? new AppMessage.ShowPage(page, Start.Section) : null, Start.Activate);
            }

            _ = Task.Run(() => link.RunAsync(_token));
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Opens the window, or brings it forward, as a second start asks; may be called on any thread.</summary>
    public void BringForward() => Dispatcher.UIThread.Post(() => OpenWindow());

    /// <summary>
    /// On the UI thread: opens the settings window at <paramref name="page"/>'s page and section, when given, activated
    /// unless not <paramref name="activate"/>, or brings it forward at that page when it is open, or leaves it where it
    /// is when not <paramref name="activate"/>, so that it never takes the focus from the game (GAME-20).
    /// </summary>
    private void OpenWindow(AppMessage.ShowPage? page = null, bool activate = true)
    {
        // A UI the app asked to close opens nothing, so that it ends.
        if (_follower.Closing)
        {
            return;
        }

        if (_window is not null)
        {
            if (page is { } shown)
            {
                _settings.Show(shown.Page, shown.Section);
            }

            if (activate)
            {
                _window.BringForward();
            }

            return;
        }

        // A window that opens takes the page asked for, or the one the setup's state chooses
        // (docs/app-ui.md).
        _settings.Opening(page?.Page, page?.Section);
        _window = new MainWindow { DataContext = _settings, ShowActivated = activate };
        _window.Closed += (_, _) =>
        {
            _window = null;
            _ = WindowClosedAsync();
        };
        _window.Show();
    }

    /// <summary>
    /// On the UI thread: opens the report window, or brings it forward, as the tray's "Report" asks, at its unplaced
    /// entries' page when <paramref name="unplaced"/>, as "Label entries" asks (docs/report-window.md). It
    /// opens at the period last picked, asked for again so that its figures are of now.
    /// </summary>
    private void OpenReport(bool unplaced)
    {
        // A UI the app asked to close opens nothing, so that it ends.
        if (_follower.Closing)
        {
            return;
        }

        if (unplaced)
        {
            _report.ShowUnplaced(again: _reportWindow is not null);
        }

        if (_reportWindow is not null)
        {
            _reportWindow.BringForward();
            return;
        }

        _reportWindow = new ReportWindow { DataContext = _report };
        _reportWindow.Closed += (_, _) =>
        {
            _reportWindow = null;
            EndIfNothingLeft();
        };
        _reportWindow.Show();
        if (_linkState.Value is Connected)
        {
            _report.Opened();
        }
    }

    /// <summary>
    /// On the UI thread: the window closed. One opened while the setup was not seen sends <c>setupSeen</c> first, so
    /// that the app has it before the process may end; then the process ends if nothing is left.
    /// </summary>
    private async Task WindowClosedAsync()
    {
        // The UI may stay connected for the overlay, so the app is told, to cancel an action that needs the window.
        _ = _link?.SendAsync(new UiMessage.WindowClosed(), _token);
        if (_settings.WindowClosed() && _link is { } link)
        {
            _sendingSetupSeen = true;
            try
            {
                await link.SendAsync(new UiMessage.SetupSeen(), _token);
            }
            finally
            {
                _sendingSetupSeen = false;
            }
        }

        EndIfNothingLeft();
    }

    /// <summary>
    /// On the UI thread: the app asked the UI to close, as before it applies an update. The window is closed and the
    /// overlay hidden, and the process ends.
    /// </summary>
    private void Close()
    {
        _follower.CloseAsked();
        _window?.Close();
        _reportWindow?.Close();
        ShowOverlay();
    }

    /// <summary>On the UI thread: the link changed state.</summary>
    private void LinkChanged(LinkState state)
    {
        _linkState = state;
        _model.ShowLink(state);
        _settings.StatusPage.ShowLink(state);
        if (state.Value is Connected)
        {
            // The Voice Files page shows what is in place as soon as the app answers.
            _ = _link?.SendAsync(new UiMessage.OfferDownloads(), _token);

            // The Phrases page, shown as the window connects, asks for its list then, since it asked of no app as it opened.
            if (ReferenceEquals(_settings.Current, _settings.Phrases))
            {
                _ = _link?.SendAsync(new UiMessage.ListPhrases(), _token);
            }

            // So does the Notes page.
            if (ReferenceEquals(_settings.Current, _settings.Notes))
            {
                _ = _link?.SendAsync(new UiMessage.ListNotes(), _token);
            }

            if (_keyChangeOwed is { } service)
            {
                _keyChangeOwed = null;
                _ = TellKeyChangedAsync(service);
            }

            // An open report window asks again, since it asked of no app, or of the one that went.
            if (_reportWindow is not null)
            {
                _report.Opened();
            }
        }
        else
        {
            _report.Forget();
            _model.Forget();
            _settings.Actions.Forget();
            _settings.VoiceFiles.Show(null);
            _settings.PushToTalk.ShowHeard(null);
            _settings.VoiceChat.Show(null);
            _settings.Audio.Playback.Clear();
            _settings.Audio.Microphone.Clear();
            _settings.GameData.Show(null);
            _settings.Phrases.Show(null);
            _settings.Notes.Show(null);
            _settings.Overlay.Show(null);
            _settings.ShowSetup(null);
            _settings.StatusPage.ShowActivity(null);
            _settings.StatusPage.ShowTelemetry(null);
            _settings.GameTelemetry.Show(null);
            _settings.StatusPage.ShowVoice(null);
            _status.Show(null);
            _status.ShowTelemetry(null);
            _status.ShowVoice(null);
            _voice.Clear();
            _conversation.Clear();
            _hydrogen.Show(null);
            _tripFuel.Show(null);
            _earnings.Show(null);
            ShowEntries([]);
        }

        _follower.LinkChanged(state);
        ShowOverlay();
    }

    /// <summary>
    /// On the UI thread: watches the front window while the overlay follows a game, and shows the overlay on the game's
    /// monitor while the game or the overlay is in front, or hides it (docs/overlay.md "Being in Front"); then ends the
    /// process if nothing is left.
    /// </summary>
    private void ShowOverlay() => _ = DrawOverlay();

    /// <summary>
    /// On the UI thread: <see cref="ShowOverlay"/>'s work; null, unless the interactive mode closed again at once, and
    /// then why, for a press that opened it to report.
    /// </summary>
    private ModeOutcome? DrawOverlay()
    {
        WatchTheFront();
        var interactive = _follower.Interactive;
        if (_modeShown && !interactive)
        {
            CloseMode();
        }

        // The status panel shows its every line in the interactive mode, and its first alone in the always-on mode.
        _status.Whole = interactive;
        if (_follower.Shown)
        {
            var work = _gameMonitor is { } monitor ? ForegroundWatch.WorkArea(monitor) : null;
            foreach (var panel in OverlayPanel.All)
            {
                var shows = interactive
                    ? panel.Modes.HasFlag(PanelModes.Interactive)
                    : panel.Modes.HasFlag(PanelModes.AlwaysOn) && ShownOf(panel) && HasSomething(panel);
                if (shows)
                {
                    var window = PanelOf(panel);
                    window.SetInteractive(interactive);
                    window.ShowOn(work);
                }
                else
                {
                    _panels.Find(window => window.Panel == panel)?.Hide();
                }
            }

            // The backdrop follows the game's monitor while the mode is open, as the panels do. A mode that can't show
            // its backdrop or take the front closes again at once (OverlayFollower.ModeRefused).
            if (interactive && ModeRefusal() is { } refusal)
            {
                // Drawn closed in full, the panels made interactive above included.
                _modeShown = true;
                _follower.ModeRefused();
                ShowOverlay();
                return refusal;
            }
        }
        else
        {
            foreach (var window in _panels)
            {
                window.Hide();
            }
        }

        EndIfNothingLeft();
        return null;
    }

    /// <summary>
    /// On the UI thread: a press of the overlay's hotkey, which opens the interactive mode while the overlay is shown,
    /// keeping the window in front, or closes it and makes that window the foreground again (GAME-24). Windows lets
    /// the UI take the foreground since the background app passed it the right with the press, and lets it give it
    /// back since its own window is in front.
    /// </summary>
    private void HotkeyPressed()
    {
        var change = _follower.HotkeyPressed();

        // Read before the redraw, whose try of a watch that could not be set may change it.
        var unwatched = _follower.FrontUnwatched;
        switch (change)
        {
            case ModeChange.Opened:
                _keptFront = ForegroundWatch.Foreground();
                break;
            case ModeChange.Closed:
                _ = ForegroundWatch.BringBack(_keptFront);
                break;
            case ModeChange.None:
                break;
        }

        var refusal = DrawOverlay();

        // The UI keeps no log, so what the press did is sent for the app's (docs/app-pipe.md "The Overlay").
        var outcome = change switch
        {
            ModeChange.Opened => refusal ?? ModeOutcome.Opened,
            ModeChange.Closed => ModeOutcome.Closed,
            _ when unwatched => ModeOutcome.FrontNotWatched,
            _ => ModeOutcome.OverlayNotShown,
        };
        if (_link is { } link)
        {
            _ = link.SendAsync(new UiMessage.HotkeyOutcome(outcome), _token);
        }
    }

    /// <summary>
    /// On the UI thread: shows the interactive mode's backdrop, and draws the mode open unless it is already; null when
    /// both did, else why the mode can't stay open.
    /// </summary>
    private ModeOutcome? ModeRefusal() =>
        !ShowBackdrop() ? ModeOutcome.BackdropNotShown
        : !_modeShown && !OpenMode() ? ModeOutcome.FrontNotTaken
        : null;

    /// <summary>
    /// On the UI thread: shows the interactive mode's backdrop over the game's monitor, made the first time; whether it
    /// shows.
    /// </summary>
    private bool ShowBackdrop()
    {
        if (_backdrop is null)
        {
            _backdrop = new BackdropWindow();
            _backdrop.Closed += (_, _) => _backdrop = null;
        }

        return _backdrop.ShowOver(_gameMonitor is { } monitor ? ForegroundWatch.MonitorArea(monitor) : null, _hotkey);
    }

    /// <summary>
    /// On the UI thread: draws the interactive mode open over the backdrop just shown, with the panels already shown
    /// framed and taking input: the panels raised above the backdrop, and the conversation panel activated with its
    /// field focused, so that the keyboard comes to the overlay and leaves the game (docs/overlay.md "The Modes"), and
    /// the conversation's history asked for; whether one of the overlay's windows took the front.
    /// </summary>
    private bool OpenMode()
    {
        _modeShown = true;
        foreach (var window in _panels.Where(window => window.IsVisible))
        {
            window.Raise();
        }

        _panels.Find(window => window.Panel is OverlayPanel.Conversation && window.IsVisible)?.TakeTheFocus();
        if (!IsOverlayWindow(ForegroundWatch.Foreground()))
        {
            return false;
        }

        if (_link is { } link)
        {
            _ = link.SendAsync(new UiMessage.ListConversation(), _token);
        }

        return true;
    }

    /// <summary>
    /// Sends a typed question to the app, and puts it back in the conversation panel's field if it could not be sent, as
    /// when the link went just then.
    /// </summary>
    private async Task AskTypedAsync(BackgroundLink link, string question)
    {
        if (!await link.SendAsync(new UiMessage.AskTyped(question), _token).ConfigureAwait(false))
        {
            Dispatcher.UIThread.Post(() => _conversation.GiveBack(question));
        }
    }

    /// <summary>
    /// On the UI thread: draws the interactive mode closed: every panel lets clicks through and stops taking the focus
    /// again, and the backdrop hides (GAME-24). The focus is left where it is: a press gave it back before this.
    /// </summary>
    private void CloseMode()
    {
        _modeShown = false;
        _keptFront = 0;
        foreach (var window in _panels)
        {
            window.SetInteractive(false);
        }

        _backdrop?.Hide();
    }

    /// <summary>
    /// On the UI thread: starts watching the front window for the game the overlay follows, or stops watching as it
    /// follows none, so that no hook runs between games. A watch that could not be set hides the overlay and is tried
    /// again at each redraw and every few seconds, so that the overlay never stays over another window (GAME-14) and
    /// comes back once a watch is set.
    /// </summary>
    private void WatchTheFront()
    {
        if (_follower.GameProcess == _watched && (_watched is null || _watch is not null))
        {
            return;
        }

        _watch?.Dispose();
        _watch = null;
        _gameMonitor = null;
        _watched = _follower.GameProcess;
        if (_watched is { } game)
        {
            (_watch, var now) = ForegroundWatch.Start(game, IsOverlayWindow, front =>
            {
                TakeFront(front);
                ShowOverlay();
            });
            if (_watch is null)
            {
                _follower.WatchFailed();
            }
            else
            {
                TakeFront(now);
            }
        }

        RetryTheWatch(_watched is not null && _watch is null);
    }

    /// <summary>On the UI thread: starts or stops the timer that tries a watch that could not be set again.</summary>
    private void RetryTheWatch(bool retry)
    {
        if (retry && _watchRetry is null)
        {
            _watchRetry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _watchRetry.Tick += (_, _) => ShowOverlay();
        }

        if (_watchRetry is { } timer)
        {
            timer.IsEnabled = retry;
        }
    }

    /// <summary>On the UI thread: keeps whether the game or the overlay is in front, and the game's monitor while it is.</summary>
    private void TakeFront(FrontWindow front)
    {
        _follower.FrontChanged(front);
        if (front.GameMonitor is { } monitor)
        {
            _gameMonitor = monitor;
        }
    }

    /// <summary>On the UI thread: the window of <paramref name="panel"/>, made the first time it is shown.</summary>
    private PanelWindow PanelOf(OverlayPanel panel)
    {
        if (_panels.Find(window => window.Panel == panel) is { } made)
        {
            return made;
        }

        var window = new PanelWindow(panel, new PanelModels(_status, _voice, _conversation, _hydrogen, _tripFuel, _earnings));
        window.ShowEntry(PlaceOf(panel), ShownOf(panel));
        // Each sends the other's latest choice too, so that a drop and a flip made before the app answers keep both.
        window.Dropped += (dropped, place) => _ = SetPanelAsync(dropped, place, dropped.WantedShown);
        window.ShownChosen += (flipped, shown) => _ = SetPanelAsync(flipped, flipped.WantedPlace, shown);
        if (_panels.Count == 0)
        {
            // The game's monitor is read again as the displays change.
            window.Screens.Changed += (_, _) => ShowOverlay();
        }

        _panels.Add(window);
        return window;
    }

    /// <summary>
    /// Whether <paramref name="panel"/> has something to show, so that the voice panel's window is shown only from a
    /// stage or a line until it fades, and hidden at rest, when it draws nothing, and a reading's only while it
    /// has one. The conversation panel shows in the interactive mode alone, so it has nothing to show outside it.
    /// </summary>
    private bool HasSomething(OverlayPanel panel) => panel switch
    {
        OverlayPanel.Status => _status.LedgerProblem,
        OverlayPanel.Voice => _voice.Showing,
        OverlayPanel.Conversation => false,
        OverlayPanel.Hydrogen => _hydrogen.Showing,
        OverlayPanel.TripFuel => _tripFuel.Showing,
        OverlayPanel.Earnings => _earnings.Showing,
    };

    /// <summary>
    /// On the UI thread: the panels' entries the app sent, or none as the link goes: each panel's window shows its entry,
    /// or its default where it has none.
    /// </summary>
    private void ShowEntries(IReadOnlyList<PanelEntry> entries)
    {
        _entries = entries.DistinctBy(entry => entry.Panel).ToDictionary(entry => entry.Panel);
        foreach (var window in _panels)
        {
            window.ShowEntry(PlaceOf(window.Panel), ShownOf(window.Panel));
        }
    }

    /// <summary>The place of <paramref name="panel"/> as the app holds it, or its default.</summary>
    private PanelPlace PlaceOf(OverlayPanel panel) =>
        _entries.TryGetValue(panel.Name, out var entry) ? PanelPlace.Of(entry) : panel.DefaultPlace;

    /// <summary>Whether <paramref name="panel"/> shows in the always-on mode, as the app holds it; shown by default.</summary>
    private bool ShownOf(OverlayPanel panel) => !_entries.TryGetValue(panel.Name, out var entry) || entry.Shown;

    /// <summary>
    /// Asks the app to keep a panel's place and switch (docs/overlay.md "Placing a Panel"). The panel shows where the app
    /// answers it holds; one that could not be sent goes back at once to what the app holds.
    /// </summary>
    private async Task SetPanelAsync(PanelWindow window, PanelPlace place, bool shown)
    {
        var sent = _link is { } link
            && await link.SendAsync(new UiMessage.SetPanel(window.Panel.Name, shown, place.Corner, place.X, place.Y), _token).ConfigureAwait(false);
        if (!sent)
        {
            Dispatcher.UIThread.Post(() => window.ShowEntry(PlaceOf(window.Panel), ShownOf(window.Panel)));
        }
    }

    /// <summary>Whether <paramref name="window"/> is one of the overlay's own: a panel's or the backdrop's.</summary>
    private bool IsOverlayWindow(nint window) =>
        _panels.Exists(panel => panel.TryGetPlatformHandle()?.Handle == window)
        || (_backdrop is { } backdrop && backdrop.TryGetPlatformHandle()?.Handle == window);

    /// <summary>
    /// On the UI thread: ends the process when neither the window nor the overlay is shown, nor asked for, and no
    /// <c>setupSeen</c> is being sent.
    /// </summary>
    private void EndIfNothingLeft()
    {
        if (!_ending && !_sendingSetupSeen && _follower.NothingLeft(_window is not null || _reportWindow is not null, _linkState))
        {
            _ending = true;
            _desktop?.Shutdown();
        }
    }

    // A key kept or removed while no app was connected is told once one is, so that a refusal of the key before is
    // forgotten there too.
    private async Task TellKeyChangedAsync(string service)
    {
        if (_link is not { } link || !await link.SendAsync(new UiMessage.KeyChanged(service), _token))
        {
            Dispatcher.UIThread.Post(() => _keyChangeOwed = service);
        }
    }

    // A change no app was connected to take is put back, since the window shows what the app holds.
    private async Task RequestAsync(UiMessage change, Action putBack)
    {
        if (_link is not { } link || !await link.SendAsync(change, _token))
        {
            Dispatcher.UIThread.Post(putBack);
        }
    }
}
