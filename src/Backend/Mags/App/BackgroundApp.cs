using System.Globalization;
using System.Runtime.InteropServices;
using Mags.App.Actions;
using Mags.App.Native;
using Mags.Game;
using Mags.Game.Bindings;
using Mags.Game.GameLog;
using Mags.Game.Input;
using Mags.Game.Telemetry;
using Mags.Game.Telemetry.Decoding;
using Mags.Game.Telemetry.Grpc;
using Mags.Game.Telemetry.Layer;
using Mags.Game.Telemetry.Setup;
using Mags.GameState;
using Mags.Install;
using Mags.Keys;
using Mags.Ledger;
using Mags.Logging;
using Mags.Pipe;
using Mags.Protocol;
using Mags.Scheduling;
using Mags.Text;
using Mags.Voice;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;
using Mags.Voice.Commands;
using Mags.Voice.Llm;
using Mags.Voice.Native;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;
using Mags.Voice.Speaking;
using Mags.VoiceFiles;
using Velopack;

namespace Mags.App;

/// <summary>
/// The tray icon, as far as the app needs it, so that a test stands in for the window.
/// </summary>
internal interface ITray : IHotkeyRegistrar
{
    /// <summary>
    /// Shows the icon and runs until <see cref="Close"/>, on the thread that calls it, handing the player's choices to
    /// <paramref name="commands"/>.
    /// </summary>
    void Run(string tooltip, IAppCommands commands);

    /// <summary>Shows a new tooltip; any thread.</summary>
    void SetTooltip(string text);

    /// <summary>Removes the icon and ends <see cref="Run"/>; any thread.</summary>
    void Close();
}

/// <summary>
/// The background app's composition root (docs/app-wiring.md "The Wiring"): builds every part by hand and starts them
/// in order. While the game is not running, only the detection's check runs, every 5 seconds. When the game
/// starts, it tails <c>Game.log</c> and connects to the telemetry; when the game exits, it stops both. The
/// recorder turns what happens into the ledger's records and the writer appends them after each batch of the dispatcher.
/// </summary>
internal sealed class BackgroundApp : IAppCommands, IDisposable
{
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly StartWithWindows _startup;
    private readonly ITray _tray;
    private readonly ILauncher _launcher;
    private readonly string _folder;

    private readonly Dispatcher _dispatcher;
    private readonly GameDetection _detection;
    private readonly GameLogSource _gameLog;
    private readonly TelemetryRun _run;
    private readonly LedgerWriter _writer;
    private readonly Recorder _recorder;

    // What the game shows now for the next trip, from the recorder's own input (docs/ledger-measures.md "The Fuel a Leg Usually Takes").
    private readonly CurrentTrip _trip = new();

    // The contracts the player is on in this run of the game, from the recorder's own input, those it skips included (docs/crew-member-store.md "The Tables").
    private readonly ContractsNow _contracts = new();
    private readonly LogMomentsNow _moments = new();
    private readonly TelemetryConnection _connection;
    private readonly AppShutdown _shutdown;
    private readonly List<IDisposable> _readingSubscriptions = [];
    private readonly PushToTalk _pushToTalk;
    private readonly SettingsChatMute _mute;

    // The playback device, told the settings' each time voice loads, as the mute key is.
    private readonly IAudioOutput _output;

    // The microphone push-to-talk opens, told the settings' pick as the playback device is.
    private readonly IMicrophone _microphone;
    private readonly TelemetryActions _actions;

    // Whether telemetry is switched on, checked on the dispatcher while a window shows it (docs/telemetry.md "The Setup
    // Check"); the telemetry's and voice's states last sent to the connected UI, so that each is sent once at each change;
    // and the game's build as this run's Game.log named it, for the Status page.
    private readonly TelemetrySetup _telemetrySetup;
    private readonly TelemetrySwitch _telemetrySwitch;

    // Whether the check finds a line or the variable missing, read by the tray's menu; and whether the tooltip says the
    // service is not switched on, set on the dispatcher.
    private volatile bool _telemetryMissing;
    private bool _telemetryOffShown;
    private AppMessage.TelemetryState? _telemetrySent;
    private AppMessage.VoiceState? _voiceSent;
    private string? _gameBuild;
    private readonly InputQueue _queue;
    private readonly CommandRunner _commands;
    private readonly Speaker _speaker;
    private readonly LlmSender _llm;
    private readonly Answers _answers;
    private readonly FollowUps _followUps = new(TimeProvider.System);
    private readonly Callouts _callouts = new();
    private readonly CalloutClock _calloutClock;

    // The callouts' input, which hands every input to the trip after the recorder.
    private readonly CalloutFeed _feed;

    // The situation's times and fuel latch, on the dispatcher.
    private readonly SituationWatch _situation = new(TimeProvider.System);

    // Mags's moments (docs/voice-callouts.md "Mags's Moments"): the watch and what it reads, on the dispatcher, and the
    // moment's exchange. Whether a push-to-talk button is held, and whether the player was out of the universe or in
    // trouble at the last tick, read by the speaker's thread as a remark is about to play.
    private readonly MomentWatch _momentWatch;
    private readonly Func<DateTimeOffset, MomentNow> _momentNow;
    private readonly LossStops _lossStops;
    private readonly Moments _remarks;
    private volatile bool _buttonHeld;
    private volatile bool _momentTrouble;
    private volatile bool _momentAway = true;
    private readonly DebriefTriggers _debriefs;
    private readonly TripFuelCheck _tripFuel;

    // The hydrogen and trip fuel panels' readings, from the callouts' input, on the dispatcher.
    private readonly OverlayReadings _readings;

    // The earnings panel's reading, from the ledger's derivation, worked out only while an overlay shows it.
    private readonly EarningsWatch _earnings;
    private readonly ReportAsks _reportAsks;
    private readonly UnplacedAsks _unplacedAsks;
    private readonly NotesAsks _notesAsks;
    private readonly CollectionCounts _collections;

    // The store of places and whether it needs updating, on the dispatcher; the flag the tray's menu reads, from any thread.
    private readonly PlacesStatus _places;
    private readonly FileSystemWatcher? _placesWatcher;
    private volatile bool _placesNeedUpdate;

    // The contracts' factions of the universe's files, which the ledger's load reads itself (docs/ledger-runs.md "A Contract's Faction").
    private readonly ContractFactionFiles _factions;

    // The crew member's store, opened on the dispatcher as the app starts and held until it exits (docs/crew-member-store.md "The Tables"); null until
    // then, or when SQLite failed to open it. Read from any thread.
    private volatile StoreFill? _storeFill;
    private readonly Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> _ledgerRecords;

    // The LLM's query over the store, the one tool that reads the ledger (docs/crew-member-query.md, docs/voice-llm-views.md "The Store's Query").
    private readonly StoreQueries _storeQueries;
    private readonly Func<NowReadings> _nowReadings;

    // Cancelled at the shutdown's first step, so that a build of the store still waiting on the dispatcher ends.
    private readonly CancellationTokenSource _storeStop = new();

    // The settings' file watched, so that a button picked or a device chosen while the app runs takes effect.
    private readonly FileSystemWatcher? _settingsWatcher;

    // The pipe the UI process talks to (docs/app-pipe.md); null when the app was built without one, as in a test.
    private readonly PipeServer? _pipe;

    // The settings window's actions, one at a time (docs/app-pipe.md "The Actions"), and the Voice Files page's
    // downloads, with the downloader they hold for the app's life.
    private readonly ActionRunner _windowActions;
    private readonly ButtonPicks _buttonPicks;
    private readonly MuteKeySetup _muteKeySetup;
    private readonly DeviceSetting _playbackChoice;
    private readonly DeviceSetting _microphoneChoice;
    private readonly SpeakingActions _speakingActions;
    private readonly GameDataUpdate _gameDataUpdate;
    private readonly PhraseList _phraseList;
    private readonly OverlayHotkeySetup _overlayHotkey;

    // Set on the dispatcher once the tray's window exists, from when a hotkey the settings read name is registered.
    private bool _trayReady;
    private readonly ModelDownloader _modelDownloader;
    private readonly DownloadOffers _downloadOffers;

    // The event Show (docs/app.md "The Process"), listened to once the app runs; null when the app was built without it,
    // as in a test.
    private readonly AppEvents? _events;

    // Looks for an update when the game is not running (docs/app-install.md "Updates"); null when the app was built
    // without one, as in a test. The tray's line about the feed, set on the dispatcher.
    private readonly Updater? _updater;
    private string? _updateNote;

    // On the dispatcher: whether the detection has made its first check, so that the look it starts is the start's, and
    // whether an update is being applied. The version the tray's "Update to" offers, read by its menu.
    private bool _detectionChecked;
    private bool _applyingUpdate;
    private volatile string? _updateOffered;

    // The UI's single instance, which an update waits on (docs/app-install.md "Updates").
    private readonly string _uiMutexName;

    // The game's folder while it is not running and none is set (GameFolders.Default, or another in a test).
    private readonly string _defaultGameFolder;

    /// <summary>How long an update waits for the UI it asked to close to end, before it gives up.</summary>
    public static readonly TimeSpan UiCloseWait = TimeSpan.FromSeconds(10);

    // On the dispatcher: whether a UI is connected, and the app's state last sent to it, so that a state is sent once
    // at each change (docs/app-pipe.md "The Overlay").
    private bool _uiConnected;

    // On the dispatcher: the presses of the overlay's hotkey sent to the connected UI and not yet answered with an
    // outcome, at most a few, so that an outcome is logged only in answer to a press (docs/app-pipe.md "The Overlay").
    private const int MaxPressesUnanswered = 4;
    private int _pressesUnanswered;
    private AppMessage.AppState? _appStateSent;

    // On the dispatcher: the last conversation line's id, and the exchange the voice panel waits on, if any, so that its
    // first sentence or its end, and no other's, ends the wait (docs/overlay.md "The Voice Panel").
    private int _lineId;

    // The conversation's history, in memory alone (docs/overlay.md "The History"); on the dispatcher.
    private readonly ConversationHistory _history = new();
    private CancellationToken? _waitingOn;

    // On the dispatcher: the voice panel's stage now, sent again as a UI connects or the overlay is switched on while
    // it is not idle, so that a wait or a press already under way shows.
    private VoicePanelStage _stage = new VoicePanelStage.Idle();

    // On the dispatcher: whether the speaker plays what it started, from a line it started until it says it finished.
    private bool _speaking;

    // The setup's state as last sent to the UI, on the dispatcher, so that it is sent once at each change, and what it
    // is worked out from (docs/app-pipe.md "The Settings").
    private AppMessage.SetupState? _setupStateSent;

    // The store of places' state last sent to the connected UI, so that an unchanged one is not sent again; dispatcher.
    private AppMessage.GameDataState? _gameDataSent;
    private readonly SetupCheck _setupCheck;

    // The page asked for while no UI was connected, sent to the next UI that connects, since a UI already running but
    // not connected takes the page's start as a second start, which brings its window forward without the page.
    private AppMessage.ShowPage? _pageAsked;
    private AppMessage.ShowReport? _reportAsked;

    // Whether the settings window was asked for while the game had the focus and no UI was connected, which sends
    // showSettingsBehind to the next UI that connects, since a UI already running takes no start with --no-activate.
    private bool _behindAsked;

    // The game's folder in the settings as last checked (GAME-21), on the dispatcher: the install the game's parts take,
    // read from their own threads, and why none is; and why, as last logged, so that each problem is logged once in turn.
    private volatile GameInstall? _settingFolder;
    private GameFolderProblem? _gameFolderProblem;
    private GameFolderProblem? _gameFolderNoted;

    // Says whether the game has the focus, so that a settings window the app opens does not take it (GAME-20).
    private readonly IGameKeyboard _keyboard;

    // Whether the overlay's switch is on, as the settings hold it: changed on the dispatcher, read by the tray's menu
    // (OverlayOn). Whether a UI that went while the game runs has been started again in this run, so that a UI that went
    // as the game started again, or as the switch came back on, follows the game, and one that fails is started once.
    private volatile bool _overlayOn;
    private bool _uiStartedAgain;

    // Changed on the dispatcher; read by the tray's menu on its own thread (CalloutsOn, DebriefsOn, RemarksOn).
    private volatile Settings _settings;
    private volatile bool _startsWithWindows;

    // Whether the LLM's key was set when voice was last loaded or its settings read, for the note on voice's line.
    private volatile bool _answerKeySet = true;

    // Whether voice is being loaded off the dispatcher, set and cleared on the dispatcher and read by the tray's menu;
    // whether it is to be tried again once that load ends; and the buttons it was loaded with.
    private volatile bool _voiceLoading = true;
    private bool _voiceAgain;
    private PushToTalkButtons? _voiceButtons;

    // Keeps a load's start of the speaker and push-to-talk apart from the shutdown's release of voice; set under it once
    // the release has begun.
    private readonly Lock _voiceGate = new();
    private bool _voiceReleased;

    // The speech model's recogniser and the universe's names its prompt is built from, given one read at a time, so that
    // the last read is the last given (docs/voice-commands.md "Matching").
    private readonly Recogniser _recogniser;
    private readonly PromptNameFiles _promptNames;
    private readonly Lock _namesGate = new();

    // Set while a read of the names waits to start, so that a burst of the watcher's events queues one.
    private int _namesQueued;

    // How often a settings' file that can't be read for now is read again, and after how long.
    private const int SettingsRetries = 3;
    private static readonly TimeSpan SettingsRetryWait = TimeSpan.FromMilliseconds(500);
    private int _settingsRetries;

    /// <param name="process">Finds the game's process.</param>
    /// <param name="launcher">Opens Explorer and the console commands for the player.</param>
    /// <param name="folder">The app's folder, whose <c>cache</c> holds the telemetry definitions.</param>
    /// <param name="voice">The devices voice reads and sends to.</param>
    /// <param name="pipeName">The name of the pipe the UI process talks to; null for no pipe.</param>
    /// <param name="events">The event Show, made once the mutex was held, which the app disposes; null for none.</param>
    /// <param name="updater">Looks for an update, which the app disposes; null for none.</param>
    /// <param name="uiMutexName">The UI's single instance, which an update waits on; another in a test.</param>
    /// <param name="defaultGameFolder">
    /// The game's folder used while it is not running and none is set: LIVE in the default install folder, or one that
    /// is not there in a test, so that a test never reads the PC's own install.
    /// </param>
    public BackgroundApp(
        AppLog log,
        Settings settings,
        SettingsStore store,
        IGameProcess process,
        StartWithWindows startup,
        ITray tray,
        ILauncher launcher,
        string folder,
        VoiceParts voice,
        string? pipeName = null,
        AppEvents? events = null,
        Updater? updater = null,
        string uiMutexName = Contract.UiMutexName,
        string? defaultGameFolder = null)
    {
        _log = log;
        _defaultGameFolder = defaultGameFolder ?? GameFolders.Default;
        _events = events;
        _updater = updater;
        _uiMutexName = uiMutexName;
        _settings = settings;
        _startsWithWindows = settings.StartWithWindows;
        _overlayOn = settings.Overlay;
        CheckGameFolder();
        _store = store;
        _startup = startup;
        _tray = tray;
        _launcher = launcher;
        _folder = folder;

        _dispatcher = new Dispatcher(log);
        _places = new PlacesStatus(folder, log, () => _storeFill?.Store);
        _setupCheck = new SetupCheck(folder, voice.Keys);
        _keyboard = voice.Keyboard;
        _factions = new ContractFactionFiles(folder);
        _collections = new CollectionCounts(log, TimeProvider.System);
        var scheduler = new Scheduler(_dispatcher, TimeProvider.System, log);
        _readings = new OverlayReadings(() => _trip.Now, TimeProvider.System);
        _calloutClock = new CalloutClock(scheduler, TimeProvider.System, Callout);
        _feed = new CalloutFeed(_trip, TimeProvider.System, Callout);
        var layer = new GameStateLayer(GameSignals.All, log, GameReadings.All);

        _detection = new GameDetection(scheduler, layer, process, TimeProvider.System, log);

        // The folder while the game runs; null while it is absent, as TelemetryRun expects.
        GameInstall? Install() => GameFolders.WhileRunning(_detection.IsRunning, _detection.Install, () => _settingFolder);

        _gameLog = new GameLogSource(scheduler, layer, Install, () => _detection.StartedAt, log);

        _writer = new LedgerWriter(Path.Combine(folder, LedgerFile.FileName), Task.Delay, log);
        _writer.FailingChanged += PostTooltip;
        // The recorder takes every source through its own input, each translated by an adapter of LedgerInput
        // (docs/ledger.md "The Raw Events"), so that the ledger knows no source.
        _recorder = new Recorder(_writer, TimeProvider.System, scheduler, log);

        // The callouts count a refill by the recorder's rule alone (docs/voice-callouts.md "Hydrogen at This Burn"), and so
        // does a close call's end (docs/voice-callouts.md "The Moments").
        _recorder.Refilled += _feed.Refilled;
        _recorder.Refilled += (fuel, at) =>
        {
            if (fuel == FuelKind.Hydrogen)
            {
                TakeMoment(new MomentRefilled(at));
            }
        };
        _gameLog.EventRead += LogLine;

        var definitions = new TelemetryDefinitions(Path.Combine(folder, AppFolder.CacheName), log);
        var feed = new TelemetryFeed(
            _dispatcher.Post,
            new TelemetrySignalSource(layer, GameSignals.Effects, log),
            layer.Readings,
            TimeProvider.System,
            (facts, time) =>
            {
                foreach (var input in LedgerInput.Frame(facts, time))
                {
                    Record(input);
                }
            },
            log);

        _readingSubscriptions.AddRange(LedgerInput.SubscribeReadings(layer, Record));

        // The setup check, for the tray, the Status page and the Game Telemetry step: it checks at the app's start, at the
        // game's start and stop and as the folder may change, and counts the service's first answer in each game run.
        _telemetrySetup = TelemetrySetup.ForTheUser(SetupFolder, () => true, PostUnlessStopped, log);
        _telemetrySetup.Changed += TelemetryChanged;
        _connection = new TelemetryConnection(
            async (install, token) => (await definitions.LoadAsync(install, token)).Schema,
            TelemetryPorts.For,
            GrpcClient.Loopback,
            Task.Delay,
            feed.Frame,
            log);
        _connection.Answered += (_, _) => _dispatcher.Post(() =>
        {
            Record(new StreamChanged(Up: true));
            _telemetrySetup.Answered();

            // The shutdown stops the clock in its first step, so that an answer queued behind it starts nothing.
            if (_shutdown is { HasBegun: false })
            {
                _calloutClock.Stream(up: true);
            }
        });

        // The actions the telemetry service takes, read when it first answers and forgotten at the game's stop, so that
        // the input queue sends an action through it where it can (docs/bindings.md "Sending").
        _actions = new TelemetryActions(GrpcClient.Loopback, log);
        _connection.Answered += _actions.Answered;
        _actions.Changed += () => PostUnlessStopped(SendTelemetryState);
        _connection.StreamEnded += () =>
        {
            feed.Ended();
            _dispatcher.Post(() =>
            {
                _calloutClock.Stream(up: false);
                _situation.StreamDown();
                _momentAway = true;
                TakeMoment(new MomentTick(DateTimeOffset.UtcNow, MomentNow.Away));
                var down = new StreamChanged(Up: false);
                Record(down);
                _debriefs?.Took(down);
            });
        };

        // Nothing subscribes to the layer until the recorder exists, so the stream is asked for
        // outright while the game runs.
        _run = new TelemetryRun(layer, Install, () => true, _connection.Start, _connection.Stop, Task.Delay, _dispatcher.Post);

        // Each part's step on its own, so that one that throws still leaves the game's run tailed and streamed.
        _detection.Changed += () =>
        {
            if (!_detection.IsRunning)
            {
                AppShutdown.Guarded(log, "Forgetting the game's actions", _actions.Reset);

                // "Mute callouts" lasts until the game stops, so that a mute forgotten does not silence the next session.
                _callouts.Muted = false;
                _gameBuild = null;
            }

            AppShutdown.Guarded(log, "Checking telemetry's setup", () => _telemetrySetup.GameChanged(_detection.IsRunning));

            AppShutdown.Guarded(log, "Recording the game's start or stop", () => Record(LedgerInput.Detection(_detection, GameVersion.Read)));
            if (_detection.IsRunning)
            {
                AppShutdown.Guarded(log, "Reading the store of places again", () => PlacesChanged(_places.Refresh()));
            }

            AppShutdown.Guarded(log, "Following Game.log", _gameLog.Update);
            AppShutdown.Guarded(log, "Following the telemetry", _run.Update);
            AppShutdown.Guarded(log, "Showing the state", ShowState);
            AppShutdown.Guarded(log, "Following the game with the overlay", () =>
            {
                _uiStartedAgain = false;
                FollowGame();
            });

            // The detection's first check says whether the game runs at the app's start, so that an update is looked
            // for then and at each stop, never during play, and a look still running is stopped as the game starts.
            // An update the start's look leaves downloaded is applied then (INSTALL-11).
            AppShutdown.Guarded(log, "Looking for an update", () =>
            {
                var atStart = !_detectionChecked;
                _detectionChecked = true;
                if (_detection.IsRunning)
                {
                    _updater?.Cancel();
                }
                else if (_updater?.Look(_settings.UpdateFeed) is { } look && atStart)
                {
                    _ = look.ContinueWith(
                        ended =>
                        {
                            if (ended.IsCompletedSuccessfully && ended.Result == UpdateLook.Downloaded)
                            {
                                PostUnlessStopped(ApplyAtStart);
                            }
                        },
                        TaskScheduler.Default);
                }

                OfferUpdate();
            });
        };

        if (_updater is not null)
        {
            _updater.Looked += _ => PostUnlessStopped(ShowUpdateNote);
        }

        // Voice: the mute key and the commands are checked against the player's bindings, from the game's folder while
        // it runs and the defaults while it does not. What a clip said is carried out on the dispatcher; the unmatched
        // text is not understood until #142 hands it to the LLM. What the player hears goes through the speaker's one
        // queue, which a press silences.
        _output = voice.Output;
        _output.Use(settings.PlaybackDevice);
        _speaker = new Speaker(
            voice.Output,
            voice.Voice,
            new ClipFiles(Path.Combine(folder, ClipFiles.FolderName)),
            clip => voice.Sound(SystemSounds.StandIn(clip)),
            TimeProvider.System,
            log,
            new SpelledWords(Path.Combine(folder, SpelledWords.FileName), log));
        _speaker.NotesChanged += PostTooltip;
        _speaker.Started += line => PostUnlessStopped(() => Spoken(line));
        _speaker.Finished += () => PostUnlessStopped(SpeakerQuiet);
        _speaker.Loaded += () => PostUnlessStopped(SpeakingVoiceLoaded);

        var bindings = new BindingStore(Install, DefaultActions.All, log);
        _mute = new SettingsChatMute(voice.Keyboard, () => bindings.Current);
        _queue = new InputQueue(voice.Keyboard, () => bindings.Current, _actions, Task.Delay, _dispatcher.Post, (_, _) => { }, TimeProvider.System, log);

        // One hourly bound for the questions and the debriefs together (CLOUD-7).
        // One sender for both, so that a key refused or accepted by either shows on the tray.
        var budget = new ExchangeBudget(TimeProvider.System);
        _llm = new LlmSender(voice.Llm, voice.Keys, TimeProvider.System, log);
        _llm.KeyRefusedChanged += PostTooltip;
        var ledgerRecords = LedgerRecords.FromFile(Path.Combine(folder, LedgerFile.FileName));
        _ledgerRecords = ledgerRecords;

        // The debriefs: the rules decide when one is due, the code works out its figures, and the LLM or the fallback
        // words them (docs/voice-debriefs.md "The Debriefs").
        _debriefs = new DebriefTriggers(
            ledgerRecords,
            new Debriefs(_llm, budget, _speaker.Say, TimeProvider.System, log),
            TimeZoneInfo.Local,
            TimeProvider.System,
            PostUnlessStopped,
            () => DebriefTriggers.Wanted(_settings.Debriefs, _callouts.Muted),
            log,
            _factions.Current);
        _earnings = new EarningsWatch(ledgerRecords, () => _recorder.Session, TimeZoneInfo.Local, TimeProvider.System, scheduler, PostUnlessStopped, SendVoice, log, _factions.Current);
        _reportAsks = new ReportAsks(ledgerRecords, () => _places.Index, TimeZoneInfo.Local, TimeProvider.System, PostUnlessStopped, message => _pipe?.Send(message), log, _factions.Current);
        _unplacedAsks = new UnplacedAsks(ledgerRecords, Path.Combine(folder, LedgerFile.FileName), TimeZoneInfo.Local, TimeProvider.System, PostUnlessStopped, message => _pipe?.Send(message), log);

        // One notes' file for the briefing and the Notes page, so that each sees the other's change at once.
        var notes = new NotesFile(Path.Combine(folder, NotesFile.FileName), log);
        _notesAsks = new NotesAsks(notes, PostUnlessStopped, message => _pipe?.Send(message), log);
        var ownPhrases = new OwnPhrases(_callouts, _speaker.Say, _debriefs.Requested, log);
        _commands = new CommandRunner(
            new GameCommands(_queue, () => bindings.Current, () => _detection.IsRunning),
            Reply,
            PostUnlessStopped,
            TimeProvider.System,
            log,
            Ask,
            ownPhrases.Said,
            command =>
            {
                AddLine(ConversationKind.Sent, Sentence.Capital(command.Phrase));

                // A command the game took answers or overtakes any question or offer in Mags's last answer, so it is
                // not carried to a later exchange as still open (docs/voice-llm.md "One Exchange").
                _followUps.MovedOn();
            },
            AskTypedExchange);

        // An utterance no fixed phrase matched goes to the LLM, with a query of the crew member's store and the game's
        // actions as its tools, off the dispatcher; its answer goes through the speaker's queue, and the actions it chose,
        // once checked, through the command runner, as a matched utterance's commands do.
        // The store's readings are read on the dispatcher, as the state note's are (docs/crew-member-store.md "The
        // Tables").
        _nowReadings = () => new NowReadings(
            PlayerNow.From(layer, feed.LastFrame, DateTimeOffset.UtcNow),
            ShipNow.From(layer, _trip.Now, feed.LastFrame, DateTimeOffset.UtcNow),
            _feed.Reading(DateTimeOffset.UtcNow),
            _moments.Now);
        _storeQueries = new StoreQueries(() => _storeFill, log);

        // One transcript for the answers and the moments, so that their lines never interleave in the file.
        var transcribe = Transcript.For(log);
        _answers = new Answers(
            _llm,
            new ReadingQueries(
                _dispatcher.Post,
                () => PlayerNow.From(layer, feed.LastFrame, DateTimeOffset.UtcNow),
                () => ShipNow.From(layer, _trip.Now, feed.LastFrame, DateTimeOffset.UtcNow),
                ship => _situation.Of(ship, layer.Value(GameSignals.Armistice)?.State, DateTimeOffset.UtcNow),
                new SessionNow(
                    ledgerRecords,
                    () => FileStamp.Of(Path.Combine(folder, LedgerFile.FileName)),
                    TimeZoneInfo.Local,
                    _dispatcher.Post,
                    () => (_recorder.Session, _situation.LastDied),
                    () => _places.Index,
                    log).ReadAsync),
            budget,
            _speaker.Say,
            (phrases, exchange) => PostUnlessStopped(() => _commands.Chosen(phrases, exchange)),
            TimeProvider.System,
            log,
            store: _storeQueries,
            transcribe: transcribe,
            followUps: _followUps,
            notes: notes);

        // Mags's moments: the watch opens one, under its bounds and every rule of when he never speaks, and the moment's
        // exchange gives a remark or silence (docs/voice-callouts.md "Mags's Moments"). What the game shows is read once
        // a second, on the dispatcher, from the same readings as the situation's.
        _remarks = new Moments(_llm, _answers, budget, _speaker.Say, TimeProvider.System, log, _followUps, transcribe);
        _lossStops = new LossStops(ledgerRecords, TimeZoneInfo.Local, PostUnlessStopped, stops => TakeMoment(new MomentLossStops(stops)), log);
        _momentWatch = new MomentWatch(() => new MomentGate(
            Held: _buttonHeld,
            AnswerBusy: _speaker.Busy(SpeechPriority.Answer),
            DebriefBusy: _debriefs.Busy || _speaker.Busy(SpeechPriority.Debrief),
            CalloutBusy: _speaker.Busy(SpeechPriority.Callout),
            Silent: _settings.SilentMode,
            VoiceLoaded: _speaker.VoiceLoaded,
            KeySet: _llm.HasKey(),
            Wanted: RemarksWanted));
        _momentNow = at =>
        {
            var trip = _trip.Now;
            var ship = ShipNow.From(layer, trip, feed.LastFrame, at);
            var armistice = layer.Value(GameSignals.Armistice)?.State;
            var situation = _situation.Of(ship, armistice, at);
            var seated = trip.Ship is not null;
            return new MomentNow(
                InUniverse: situation is not null && _detection.IsRunning,
                Session: _recorder.Session,
                Seated: seated,
                Landed: trip.Landed,
                Stop: trip.Stop is { } stop && _places.Index is { } index ? StopNames.PlaceOf(stop, index)?.Key : null,
                InPort: seated ? trip.Landed : armistice == GameSignals.Inside,
                FireLit: _situation.FireLit,
                FuelLow: _situation.FuelLow(at),
                LastDied: _situation.LastDied,
                Trouble: situation is Situation.UnderFire or Situation.JustDied or Situation.FuelLow
                    || ReadingQueries.NoteItems(PlayerNow.From(layer, feed.LastFrame, at), ship).Any(StateNoteTable.IsMajor));
        };

        // Fuel for the trip: a quantum target set at a named stop, seated as the pilot, is checked against the fuel its
        // route usually takes in this ship (docs/voice-callouts.md "Fuel for the Trip").
        _tripFuel = new TripFuelCheck(
            ledgerRecords,
            () => _trip.Now,
            StopNames.KeysThrough(() => _places.Index),
            StopNames.StartsThrough(() => _places.Index),
            PostUnlessStopped,
            Callout,
            TimeProvider.System,
            log);

        // An utterance is carried out on the dispatcher, and a press ends the LLM's exchange in flight, so that nothing
        // reaches the game once the player has moved on (docs/voice-llm.md "One Exchange").
        _recogniser = new Recogniser(
            voice.Speech,
            utterance => PostUnlessStopped(() => _commands.Heard(utterance)),
            TimeProvider.System,
            log,
            text => PostUnlessStopped(() => AddLine(ConversationKind.Heard, text)));
        _promptNames = new PromptNameFiles(folder);
        // The microphone the settings pick is opened at each press, Windows' default in its place while it is missing,
        // which the tooltip's note says once the Audio page's list is built below (docs/voice-listening.md "The Audio").
        _microphone = voice.Microphone;
        _microphone.Use(settings.Microphone);
        _pushToTalk = new PushToTalk(voice.Reader, voice.Microphone, _mute, _recogniser, TimeProvider.System, log);
        _pushToTalk.StatusChanged += PostTooltip;
        _pushToTalk.Held += held =>
        {
            // The speaker first, so that it says whether the press cut an answer still to be spoken.
            _buttonHeld = held;
            var answerCut = _speaker.Hold(held);
            if (held)
            {
                PostUnlessStopped(() => _commands.Pressed(answerCut));
            }
            else
            {
                PostUnlessStopped(ReleasedStage);
            }
        };
        _pushToTalk.Listening += (mode, chat) => PostUnlessStopped(() => Listening(mode, chat));
        _pushToTalk.Dropped += Dropped;

        // A credit starts the 2 minutes after which a run's debrief may be due.
        _readingSubscriptions.Add(layer.SubscribeReading(GameReadings.Balance, _debriefs.Balance));

        // A change of the balance works the earnings panel's reading out again (docs/overlay.md "Earnings").
        _readingSubscriptions.Add(layer.SubscribeReading(GameReadings.Balance, _earnings.Balance));

        // The situation keeps what the layer does not: the last credit's time, and which fire warning is lit and when
        // the last went out (docs/voice-llm-briefing.md "The Situation").
        _readingSubscriptions.Add(layer.SubscribeReading(GameReadings.Balance, _situation.Balance));
        foreach (var key in SituationWatch.FireWarnings)
        {
            _readingSubscriptions.Add(layer.Subscribe(GameSignals.Warning(key), value => _situation.Warning(key, value)));
        }

        // The settings window's actions, sent to the UI over the pipe (docs/app-pipe.md "The Actions").
        _windowActions = new ActionRunner(PostUnlessStopped, message => _pipe?.Send(message), TimeProvider.System, log);
        _modelDownloader = new ModelDownloader(voice.Downloads ?? ModelDownloader.Handler());
        _downloadOffers = new DownloadOffers(
            new VoiceDownloads(SetupFiles.Pinned, folder, _modelDownloader, new TarExtractor()),
            _windowActions,
            PostUnlessStopped,
            message => _pipe?.Send(message),
            log);

        // Key Bindings' picks of a push-to-talk button: push-to-talk stops reading the buttons for each, under the gate the shutdown's
        // release takes, so that a pick the release overtakes pauses nothing (docs/voice-listening.md "Picking a Button").
        _buttonPicks = new ButtonPicks(
            voice.Picker,
            store,
            () => bindings.Current,
            _windowActions,
            pause: () =>
            {
                lock (_voiceGate)
                {
                    return _voiceReleased ? null : _pushToTalk.Pause();
                }
            },
            resume: _pushToTalk.Resume,
            ended: PickEnded,
            inFront: voice.InFront ?? NativeMethods.InFront,
            PostUnlessStopped,
            message => _pipe?.Send(message),
            log);

        // Key Bindings' chat mute key, sent and held through push-to-talk's own, whose holds are counted, so that a
        // test that ends during a private press never lets the key up under it.
        _muteKeySetup = new MuteKeySetup(
            store,
            () => bindings.Current,
            _mute,
            _windowActions,
            voice.Wait ?? ((time, token) => Task.Delay(time, token)),
            message => _pipe?.Send(message),
            log);
        _playbackChoice = new DeviceSetting(DeviceKind.Playback, store, voice.Devices ?? AudioDevices.Playback, message => _pipe?.Send(message), log);
        _microphoneChoice = new DeviceSetting(DeviceKind.Microphone, store, voice.Microphones ?? AudioDevices.Microphones, message => _pipe?.Send(message), log);
        _microphone.PickedMissingChanged += () => PostUnlessStopped(() =>
        {
            // The Audio page's list too, which Windows' devices now differ in, so that its note and Status's agree.
            ShowState();
            SendDevices(_microphoneChoice);
        });
        _speakingActions = new SpeakingActions(_speaker, _windowActions, message => _pipe?.Send(message), log);
        _gameDataUpdate = new GameDataUpdate(launcher, _windowActions, GameFolder, message => _pipe?.Send(message), log);
        _telemetrySwitch = new TelemetrySwitch(_telemetrySetup, _windowActions, PostUnlessStopped, message => _pipe?.Send(message), log);

        // The Phrases page's list, with the player's bindings while the game runs and the defaults while it does not,
        // as voice check gives it. Its own store reads the one folder found for each list, so that the game's start or
        // end between two reads never labels the defaults as the player's; it is used on the dispatcher alone.
        GameInstall? phrasesInstall = null;
        var phraseBindings = new BindingStore(() => phrasesInstall, DefaultActions.All, log);
        _phraseList = new PhraseList(
            PhraseTable.Commands,
            () =>
            {
                phrasesInstall = Install();
                return (phraseBindings.Current, phrasesInstall is not null);
            },
            message => _pipe?.Send(message));

        // The overlay's hotkey, registered on the tray's window once it exists, and checked against the bindings again
        // each time the state is shown, as when the game starts with the player's own file (GAME-19).
        // Its state goes only to a window the dispatcher has seen connect, so that the tray's start, which may come as a
        // window connects, never sends it before the settings a window is sent first.
        _overlayHotkey = new OverlayHotkeySetup(
            store,
            () => bindings.Current,
            tray,
            message =>
            {
                if (_uiConnected)
                {
                    _pipe?.Send(message);
                }
            },
            log);

        // The overview's step follows what the downloads and the clips left in place. After the downloads voice is tried
        // again, so that what they placed is taken up with no restart; after the clips the speaker checks them again, so
        // that its note on the tray follows.
        _windowActions.Ended += (kind, _) =>
        {
            switch (kind)
            {
                case ActionKind.Downloads:
                    SendSetupState();
                    TryVoiceNow();
                    break;
                case ActionKind.MakeClips:
                    SendSetupState();
                    CheckSpeakerAgain();
                    break;

                // The file is read again as the watcher would, so that a watcher that missed the write, or none, misses
                // nothing. An update of another channel than the one loaded, as LIVE's with no game running after PTU
                // was played, loads that channel, as a start would, so that the page shows the file just written.
                case ActionKind.UpdateGameData:
                    PlacesChanged(_gameDataUpdate.Channel is { } channel && _places.Channel is { } loaded && channel != loaded
                        ? _places.Load(channel)
                        : _places.Refresh());
                    GiveSpeechNamesAgain();
                    break;
            }
        };

        _shutdown = new AppShutdown(
            _dispatcher,
            scheduler,
            _writer,
            log,
            stopReading:
            [
                // The pipe first, so that the UI asks for nothing once the app has begun to stop.
                new("the pipe", () => _pipe?.Stop()),
                new("the window's actions", () => _windowActions.Stop()),
                // The ledger's sources first, then what voice must do at once: the command runner ends the LLM's
                // exchanges and drops a command waiting before push-to-talk, so that a clip recognised meanwhile is not
                // carried out, and push-to-talk lets the mute key up, closes the capture, stops reading the buttons and
                // frees the speech model.
                new("the detection", _detection.Stop),
                new("the updates", () => _updater?.End()),
                new("Game.log", _gameLog.Stop),
                new("the telemetry", _connection.Stop),
                new("the command runner", _commands.Dispose),
                // The player's words held for a follow-up are dropped once no exchange can start (DATA-31).
                new("the follow-ups' words", _followUps.Forget),
                new("push-to-talk", _pushToTalk.Dispose),
                new("the speaker", _speaker.Silence),
                new("the callouts", () => _calloutClock.Stream(up: false)),
                new("the debriefs", _debriefs.Cancel),
                new("the report", _reportAsks.Stop),
                new("the labels", _unplacedAsks.Stop),
                new("the notes' page", _notesAsks.Stop),
                new("the input queue", _queue.Complete),
                new("the crew member's store", _storeStop.Cancel),
                new("the collection counts", _collections.Stop),
            ],
            readingStopped: () => _connection.Running,
            stopRecording: _recorder.Stop,
            releaseVoice: () =>
            {
                lock (_voiceGate)
                {
                    _voiceReleased = true;
                }

                AppShutdown.Guarded(log, "Stopping the speaker", _speaker.Dispose);
                return Task.CompletedTask;
            },
            closeTray: _tray.Close);

        // The store of places is read again when its file changes, so that an update made while the app runs takes effect
        // (docs/locations.md "Knowing When to Update"), and compared with the build each new Game.log names (LogLine).
        // The speech model's prompt takes the universe's names again then too, whichever channel's file changed.
        _placesWatcher = _places.Watch(() =>
        {
            PostUnlessStopped(() => PlacesChanged(_places.Refresh()));
            GiveSpeechNamesAgain();
        });

        // Voice is tried again when the settings change, as when a console command picks a button (docs/voice.md
        // "Loading Voice").
        _settingsWatcher = store.Watch(() => PostUnlessStopped(() => LoadVoice(settingsChanged: true)));

        // The UI process's messages are handled on the dispatcher, and none once the shutdown's first step has run.
        if (pipeName is not null)
        {
            _pipe = new PipeServer(pipeName, PostUnlessStopped, log);
            _pipe.Connected += UiConnected;
            _pipe.Disconnected += UiDisconnected;
            _pipe.Received += PipeReceived;
        }
    }

    /// <inheritdoc/>
    public bool StartsWithWindows => _startsWithWindows;

    /// <summary>Whether voice is loaded and push-to-talk listens for a press.</summary>
    public bool VoiceReady => _pushToTalk.Status.IsReady;

    /// <inheritdoc/>
    public bool OffersVoiceAgain => !_voiceLoading && !_buttonPicks.Picking && (!_pushToTalk.Status.IsReady || _speaker.ClipsMissing || _speaker.VoiceMissing);

    /// <summary>
    /// The executable's background app: takes the one-instance guard, moves what was kept under the app's old name,
    /// opens the log, reads the settings, and
    /// runs the app with its tray icon. Returns 0 at once when the app already runs, having asked it to open the settings
    /// window, and 1 when it failed.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static async Task<int> StartAsync()
    {
        using var guard = SingleInstance.TryAcquire();
        if (guard is null)
        {
            AppEvents.AskToShow();
            return 0;
        }

        // Made at once, so that a second start in the moments the app takes to start finds it.
        using var events = AppEvents.Create();

        // Before anything is written, so that the refusal is never written into the folder it refuses (INSTALL-2).
        if (!Install.InstallFolders.Check(AppFolder.Path, AppContext.BaseDirectory, text => NativeMethods.MessageBox(0, text, "Mags", NativeMethods.MB_OK_ICONERROR)))
        {
            return 1;
        }

        // A build from before the rename holds the old folder, so this one would start on a new, empty folder beside it.
        if (OldName.BuildRunning())
        {
            return 0;
        }

        // Before the log opens, so that the old folder's log moves with it and the new one starts in the moved folder.
        var moves = OldName.MoveAll();
        using var log = AppLog.Open(AppFolder.Path);
        log.Info($"Mags {Version()} started");
        foreach (var move in moves)
        {
            if (move.IsWarning)
            {
                log.Warning(move.Text);
            }
            else
            {
                log.Info(move.Text);
            }
        }

        try
        {
            var store = new SettingsStore(Path.Combine(AppFolder.Path, SettingsStore.FileName), log);
            var settings = store.Load();
            log.DebugEnabled = settings.Debug;
            log.Info($"The callouts are {(settings.Callouts ? "on" : "off")}, the debriefs {(settings.Debriefs ? "on" : "off")} and the remarks {(settings.Remarks ? "on" : "off")}");
            ProcessSettings.KeepOutOfTheWay(log);

            var executable = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Mags.exe");
            var startup = new StartWithWindows(new RegistryRunKey(), executable, log);
            startup.Apply(settings.StartWithWindows);

            // The tray is built first and gets the app's commands when it runs, so that neither needs the other to
            // exist when it is built. Every reader of Raw Input listens through the one reader, since Windows gives a
            // device's input to one window per process (docs/voice-listening.md "Reading the Button").
            var rawInput = new RawInputReader(log);
            var buttons = new RawInputButtons(rawInput, log);
            var app = new BackgroundApp(
                log,
                settings,
                store,
                new WindowsGameProcess(log),
                startup,
                new TrayWindow(log, rawInput),
                Launcher.ForThisProcess(),
                AppFolder.Path,
                new VoiceParts(
                    buttons,
                    buttons,
                    new WasapiMicrophone(log),
                    new WindowsGameKeyboard(),
                    new WhisperLoader(AppContext.BaseDirectory, Path.Combine(AppFolder.Path, SpeechFiles.Model.Name)),
                    NativeMethods.Play,
                    new CredentialKeyStore(),
                    new WasapiSpeakers(log),
                    new SherpaLoader(AppContext.BaseDirectory, Path.Combine(AppFolder.Path, SynthesisFiles.FolderName)),
                    new MessagesClient()),
                Contract.PipeName,
                events,
                new Updater(
                    new InstalledLocator(executable, new Velopack.Locators.DefaultProcessImpl(Velopack.Logging.NullVelopackLogger.Instance)),
                    FeedDownloader.Handler(),
                    log));

            // When the app was started from a terminal: SIGINT is Ctrl+C or Ctrl+Break, SIGHUP the console
            // closing, and SIGTERM logoff or shutdown. Windows ends the process once the handler of the last two
            // returns, so that they wait for the steps, as the end of the Windows session does.
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
            {
                context.Cancel = true;
                _ = app.ShutdownAsync();
            });
            using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ => app.EndSession());
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => app.EndSession());

            // An exception that reaches the top of a thread is logged (DATA-6), and the steps run before the
            // runtime ends the process. One in a task nothing awaited is logged, and the app goes on.
            UnhandledExceptionEventHandler unhandled = (_, e) =>
            {
                if (e.ExceptionObject is Exception exception)
                {
                    log.Error("An exception reached the top", exception);
                }

                app.EndSession();
            };
            EventHandler<UnobservedTaskExceptionEventArgs> unobserved = (_, e) =>
            {
                log.Error("An exception in a task was never observed", e.Exception);
                e.SetObserved();
            };
            AppDomain.CurrentDomain.UnhandledException += unhandled;
            TaskScheduler.UnobservedTaskException += unobserved;

            try
            {
                return await app.RunAsync();
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= unhandled;
                TaskScheduler.UnobservedTaskException -= unobserved;
                app.Dispose();
            }
        }
        catch (Exception e)
        {
            log.Error("The app failed to start", e);
            return 1;
        }
    }

    /// <summary>
    /// Runs the app until it is shut down: starts the loops and the detection, and keeps the tray icon on
    /// its own thread. Returns 0, or 1 when something failed that ended the app. A shutdown that begins before the
    /// tray icon exists ends it all the same: the start is skipped, and the tray is not started.
    /// </summary>
    public async Task<int> RunAsync()
    {
        var exitCode = 0;

        // The loops run before the ledger is read, so that a shutdown that begins meanwhile takes its steps. The input
        // queue's loop ends once the shutdown's first step completes it and the presses queued are sent, or is
        // cancelled at the deadline.
        _shutdown.StartLoops(_writer.WriteAsync, _queue.RunAsync);
        _collections.Start();
        StartPipe();
        _events?.Listen(OpenSettings, _log);
        PostUnlessStopped(OpenForFirstStart);

        ResumeLater(await LoadLedgerAsync());

        if (!_shutdown.HasBegun)
        {
            try
            {
                await Task.Factory.StartNew(
                    () => _tray.Run(Tooltip(), this),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            }
            catch (Exception e)
            {
                _log.Error("The tray icon failed", e);
                exitCode = 1;
            }
        }

        await ShutdownAsync();
        await _shutdown.LoopsEnded;
        return exitCode;
    }

    /// <summary>
    /// Posts the start's one item, so that the recorder resumes before the detection starts, and neither runs once a
    /// shutdown has begun: its first step is posted only after <see cref="RunAsync"/> yields, so this item can run
    /// before it. A synchronous method, so that the closure holding <paramref name="load"/> is no field of
    /// <see cref="RunAsync"/>'s state machine, and the records are released once the item has run (docs/app-measuring.md
    /// "Measuring").
    /// </summary>
    private void ResumeLater(LedgerLoad load) =>
        _dispatcher.Post(() =>
        {
            if (!_shutdown.HasBegun)
            {
                _recorder.Resume(load.Records);
                _detection.Start();

                // The universe's file is wanted whatever voice's state, for the channel of the game's folder, and is
                // loaded into the crew member's store, opened first; a failure of either is logged, so that voice still
                // loads. The store's history is built once the places are loaded.
                AppShutdown.Guarded(_log, "Opening the crew member's store", OpenStore);
                AppShutdown.Guarded(_log, "Loading the store of places", () => PlacesChanged(_places.Load(PlacesChannel())));
                AppShutdown.Guarded(_log, "Checking telemetry's setup", CheckTelemetry);
                if (_storeFill is { } fill)
                {
                    _ = BuildHistoryAsync(fill);
                }

                _voiceLoading = false;
                LoadVoice(settingsChanged: false);
            }
        });

    /// <inheritdoc/>
    public void ToggleStartWithWindows() => PostUnlessStopped(() => ChangeStartWithWindows(!_startsWithWindows));

    /// <inheritdoc/>
    public void TryVoiceAgain() => PostUnlessStopped(TryVoiceNow);

    /// <summary>
    /// On the dispatcher: tries voice again, as "Try voice again" and the end of the Voice Files page's downloads ask:
    /// the speaker checks its clips and its voice's files again, off the dispatcher, and push-to-talk is loaded again
    /// with the settings read again (docs/voice.md "Loading Voice").
    /// </summary>
    private void TryVoiceNow()
    {
        CheckSpeakerAgain();
        LoadVoice();
    }

    /// <summary>The speaker checks its clips and its voice's files again, off the dispatcher.</summary>
    private void CheckSpeakerAgain() =>
        _ = Task.Run(() =>
        {
            try
            {
                // Under the gate, so that a check the shutdown's release overtakes starts no load.
                lock (_voiceGate)
                {
                    if (!_voiceReleased)
                    {
                        _speaker.CheckAgain();
                    }
                }
            }
            catch (Exception e)
            {
                _log.Error("Checking the speaker's files again failed", e);
            }
        }, CancellationToken.None);

    /// <inheritdoc/>
    public bool CalloutsOn => _settings.Callouts;

    /// <inheritdoc/>
    public void ToggleCallouts() => PostUnlessStopped(() => SetCallouts(settings => !settings.Callouts));

    /// <summary>
    /// On the dispatcher: switches the callouts as the tray or the window asks, from the settings as the file holds them,
    /// writes it, and sends the window what was written, even when nothing was, so that a window's switch the app could
    /// not keep goes back.
    /// </summary>
    private void SetCallouts(Func<Settings, bool> wanted)
    {
        if (_store.Update(settings => settings with { Callouts = wanted(settings) }) is { } changed)
        {
            _settings = changed;
            _callouts.Enabled = changed.Callouts;
            _log.Info(changed.Callouts ? "The callouts were switched on" : "The callouts were switched off");
        }
        else
        {
            _log.Warning("The callouts' setting was not kept, since the settings can't be written");
        }

        SendSettings();
    }

    /// <summary>
    /// On the dispatcher: sends a connected window the settings it shows, as they were last written or read, with the
    /// game's folder checked again, since a link in it may have changed.
    /// </summary>
    private void SendSettings()
    {
        CheckGameFolder();
        _pipe?.Send(SettingsShown());
        SendBindingLists();
        CheckTelemetry();
    }

    /// <summary>
    /// On the dispatcher: checks telemetry's setup again, as its folder may have changed. It reads one small file and
    /// one registry value.
    /// </summary>
    private void CheckTelemetry() => _telemetrySetup.Check();

    /// <summary>
    /// On the dispatcher, after each check, answer, and start and end of an adding: the tray's "Switch on telemetry"
    /// while a line or the variable is missing, but not while <c>user.cfg</c> can't be read, since the adding reads it too;
    /// the tooltip's line while the service is off, and the window's states.
    /// </summary>
    private void TelemetryChanged()
    {
        _telemetryMissing = _telemetrySetup.Last is { Error: null, IsOn: false };
        var off = _telemetrySetup.State == TelemetryStatus.Off;
        if (off != _telemetryOffShown)
        {
            _telemetryOffShown = off;
            ShowTooltip();
        }

        SendTelemetryState();
        SendSetupState();
    }

    /// <summary>
    /// The game's folder telemetry's setup checks: <see cref="GameFolder"/>'s, while its folder is there, so that LIVE in
    /// the default folder on a PC without it counts as no folder known.
    /// </summary>
    private GameInstall? SetupFolder() => GameFolder() is { } install && Directory.Exists(install.Folder) ? install : null;

    /// <summary>On the dispatcher: sends a connected UI the telemetry's state, unless it was the last one sent.</summary>
    private void SendTelemetryState()
    {
        if (!_uiConnected)
        {
            return;
        }

        var state = StatusShown.Telemetry(_telemetrySetup.State, _telemetrySetup.Last, _actions.Count, _telemetrySetup.SaysRestart);
        if (state == _telemetrySent)
        {
            return;
        }

        _telemetrySent = state;
        _pipe?.Send(state);
    }

    /// <summary>On the dispatcher: sends a connected UI voice's state, unless it was the last one sent.</summary>
    private void SendVoiceState()
    {
        if (!_uiConnected)
        {
            return;
        }

        var state = StatusShown.Voice(_pushToTalk.Status, _settings.SilentMode, _answerKeySet, _llm.KeyRefused, _speaker.ClipsMissing, _speaker.VoiceMissing, _microphone.PickedMissing, OffersVoiceAgain);
        if (state == _voiceSent)
        {
            return;
        }

        _voiceSent = state;
        _pipe?.Send(state);
    }

    /// <summary>
    /// On the dispatcher: sends voice's state even when it was the last one sent, as to a window that asked to try
    /// voice again when it was not offered, so that its button follows.
    /// </summary>
    private void SendVoiceStateAgain()
    {
        _voiceSent = null;
        SendVoiceState();
    }

    /// <summary>On the dispatcher: shows the tooltip worked out now, and sends a connected UI voice's state with it.</summary>
    private void ShowTooltip()
    {
        _tray.SetTooltip(Tooltip());
        SendVoiceState();
    }

    /// <summary>
    /// On the dispatcher: sends a connected window the mute key and the keys it may be, when they changed, since the
    /// settings and the game's bindings decide what makes each unusable, and the phrases' list, to a window that asked
    /// for it, when the bindings changed, as the game's start or end or its folder set may change them.
    /// </summary>
    private void SendBindingLists()
    {
        if (_uiConnected)
        {
            _muteKeySetup.SendKeys(_settings);
            _phraseList.BindingsMayHaveChanged();

            // The free combination Key Bindings offers for the overlay is worked out from the bindings too.
            _overlayHotkey.SendState();
        }
    }

    /// <summary>
    /// On the dispatcher: checks the overlay's hotkey held against the bindings now (GAME-19), and lets it go when the
    /// game now uses it, as the player's own file read as the game starts may say.
    /// </summary>
    private void CheckOverlayHotkey()
    {
        if (_overlayHotkey.BindingsRead(_settings) is { } changed)
        {
            _settings = changed;
            SendSetupState();
        }
    }

    /// <summary>On the dispatcher: keeps the overlay's hotkey Key Bindings picked, or clears it for null.</summary>
    private void SetOverlayHotkey(Hotkey? hotkey)
    {
        if (_overlayHotkey.Set(hotkey, _settings) is { } changed)
        {
            _settings = changed;
        }

        ShowTooltip();
        SendSetupState();
    }

    /// <inheritdoc/>
    public void TrayReady() => PostUnlessStopped(() =>
    {
        _trayReady = true;
        _settings = _overlayHotkey.Start(_settings);
        ShowTooltip();
        SendSetupState();
    });

    /// <summary>
    /// On the dispatcher: sends a connected window the playback devices or the microphones, each with the one picked,
    /// when they changed. Listing them asks Windows' audio service, so it is done only as a window connects and as the
    /// device picked changes, never at each send of the settings.
    /// </summary>
    private void SendDevices(DeviceSetting choice)
    {
        if (_uiConnected)
        {
            choice.SendDevices(_settings);
        }
    }

    /// <summary>
    /// On the dispatcher: keeps the playback device the Audio page picked, when it is connected, or Windows' default
    /// for null, and speaks on it from the next thing said.
    /// </summary>
    private void SetPlaybackDevice(string? id)
    {
        if (_playbackChoice.Set(id, _settings) is { } changed)
        {
            _settings = changed;
            _output.Use(changed.PlaybackDevice);
        }
    }

    /// <summary>
    /// On the dispatcher: keeps the microphone the Audio page picked, when it is connected, or Windows' communications
    /// default for null, and opens it from the next press.
    /// </summary>
    private void SetMicrophone(string? id)
    {
        if (_microphoneChoice.Set(id, _settings) is { } changed)
        {
            _settings = changed;
            _microphone.Use(changed.Microphone);
        }
    }

    /// <summary>
    /// On the dispatcher: keeps the mute key Key Bindings picked, when nothing makes it unusable (LOCAL-13), and
    /// uses it from the next press.
    /// </summary>
    private void SetMuteKey(string key)
    {
        if (_muteKeySetup.Set(key, _settings) is { } changed)
        {
            _settings = changed;
            _mute.Use(changed.MuteKey);
        }
    }

    /// <summary>
    /// The settings a window shows, as they were last written or read: Start with Windows as the tray's check mark
    /// shows it, and the game's folder with why it is not used, as last checked (GAME-21).
    /// </summary>
    private AppMessage.SettingsState SettingsShown()
    {
        var (privateButton, sharedButton) = _buttonPicks.Names(_settings.Buttons);
        return new(_settings.Callouts, _settings.Debriefs, _startsWithWindows, _settings.GameFolder, _gameFolderProblem, privateButton, sharedButton, _overlayOn, _settings.SilentMode, _settings.SilentMode && _speaker.VoiceLoaded, _settings.Remarks);
    }

    /// <summary>
    /// On the dispatcher: forgets the mode's button, as Key Bindings' "Clear" asks, and sends the window what
    /// was written. Push-to-talk starts again with the buttons left as the watcher sees the settings change.
    /// </summary>
    private void ClearButton(ButtonMode mode)
    {
        if (_buttonPicks.Clear(mode) is { } changed)
        {
            _settings = changed;
            SendSetupState();
        }

        SendSettings();
    }

    /// <summary>
    /// On the dispatcher: a pick ended. The settings it wrote reach the window and the overview; push-to-talk starts
    /// again when it was reading, was asked to start meanwhile or has its first button, and is left as it was otherwise;
    /// a load the watcher asked for meanwhile is taken.
    /// </summary>
    private void PickEnded(bool restart, Settings? kept)
    {
        if (_shutdown.Stopped)
        {
            return;
        }

        if (kept is not null)
        {
            // Only the buttons, so that a change the dispatcher made since the pick's write is not undone.
            _settings = _settings with { PrivateButton = kept.PrivateButton, SharedButton = kept.SharedButton };
            SendSettings();
            SendSetupState();
        }

        if (restart)
        {
            // Forgotten, so that the load starts push-to-talk though the buttons are those it last started with.
            _voiceButtons = null;
            LoadVoice(settingsChanged: false);
        }
        else if (_voiceAgain)
        {
            LoadVoice(settingsChanged: true);
        }

        ShowTooltip();
    }

    /// <summary>
    /// Checks the game's folder in the settings (GAME-21) and holds the outcome: the install the game's parts take, or
    /// none, with why. It reads the disk, so it is made as the settings are read or changed and as a window is sent
    /// them, never at each poll. Why a folder is not used is logged, naming no path, once for each problem in turn, so
    /// that a folder set in the file and refused is told without a line at each read.
    /// </summary>
    private void CheckGameFolder()
    {
        var folder = _settings.GameFolder;
        var problem = string.IsNullOrWhiteSpace(folder) ? null : GameFolderCheck.OnDisk.Problem(folder);
        _gameFolderProblem = problem;
        _settingFolder = problem is null ? GameInstall.FromSetting(folder) : null;
        if (problem == _gameFolderNoted)
        {
            return;
        }

        _gameFolderNoted = problem;
        if (problem is { } shown)
        {
            _log.Warning($"The game's folder in the settings is not used, since {shown.Sentence}");
        }
    }

    /// <summary>
    /// On the dispatcher: keeps the game's folder the player picked in the window, or clears it with null, once
    /// <see cref="GameFolderCheck"/> passes it (GAME-21). A folder refused is not written: the window is sent the
    /// settings unchanged, then why. The path is never logged.
    /// </summary>
    private void SetGameFolder(string? folder)
    {
        var wanted = string.IsNullOrWhiteSpace(folder) ? null : folder.Trim();
        if (wanted is not null && GameFolderCheck.OnDisk.Problem(wanted) is { } problem)
        {
            _log.Warning($"The game's folder picked was not kept, since {problem.Sentence}");
            SendSettings();
            _pipe?.Send(new AppMessage.GameFolderRefused(problem));
            return;
        }

        if (_store.Update(settings => settings with { GameFolder = wanted }) is { } changed)
        {
            _settings = changed;
            _log.Info(wanted is null ? "The game's folder was cleared" : "The game's folder was set");
        }
        else
        {
            _log.Warning("The game's folder was not kept, since the settings can't be written");
        }

        SendSettings();
    }

    /// <inheritdoc/>
    public bool DebriefsOn => _settings.Debriefs;

    /// <inheritdoc/>
    public void ToggleDebriefs() => PostUnlessStopped(() => SetDebriefs(settings => !settings.Debriefs));

    /// <summary>
    /// On the dispatcher: switches the debriefs as the tray or the window asks, as <see cref="SetCallouts"/> does the
    /// callouts. The triggers read the setting as each debrief falls due, so it takes effect at once.
    /// </summary>
    private void SetDebriefs(Func<Settings, bool> wanted)
    {
        if (_store.Update(settings => settings with { Debriefs = wanted(settings) }) is { } changed)
        {
            _settings = changed;
            _log.Info(changed.Debriefs ? "The debriefs were switched on" : "The debriefs were switched off");
        }
        else
        {
            _log.Warning("The debriefs' setting was not kept, since the settings can't be written");
        }

        SendSettings();
    }

    /// <inheritdoc/>
    public bool RemarksOn => _settings.Remarks;

    /// <summary>
    /// Whether a moment may open for the Remarks switch and the mute (docs/voice-callouts.md "When He Never Speaks"),
    /// which the moments' watch reads as each moment falls due, so that a change takes effect at once.
    /// </summary>
    internal bool RemarksWanted => RemarkSwitch.Wanted(_settings.Remarks, _callouts.Muted);

    /// <inheritdoc/>
    public void ToggleRemarks() => PostUnlessStopped(() => SetRemarks(settings => !settings.Remarks));

    /// <summary>On the dispatcher: switches Mags's remarks as the tray or the window asks, as <see cref="SetDebriefs"/> does the debriefs.</summary>
    private void SetRemarks(Func<Settings, bool> wanted)
    {
        if (_store.Update(settings => settings with { Remarks = wanted(settings) }) is { } changed)
        {
            _settings = changed;
            _log.Info(changed.Remarks ? "The remarks were switched on" : "The remarks were switched off");
        }
        else
        {
            _log.Warning("The remarks' setting was not kept, since the settings can't be written");
        }

        SendSettings();
    }

    /// <summary>
    /// On the dispatcher: switches the silent mode as the Audio page asks (docs/voice.md "The Silent Mode"), writes it,
    /// and sends the window what was written, even when nothing was. The speaker takes it from the next saying.
    /// </summary>
    private void SetSilentMode(bool on)
    {
        if (_store.Update(settings => settings with { SilentMode = on }) is { } changed)
        {
            _settings = changed;
            _speaker.SetSilent(on);
            ShowTooltip();
        }
        else
        {
            _log.Warning("The silent mode's setting was not kept, since the settings can't be written");
        }

        SendSettings();
    }

    /// <summary>
    /// On the dispatcher: keeps a panel's place or switch as the overlay asks (docs/overlay.md "Placing a Panel"), only
    /// a valid entry (LOCAL-16), written with the settings, and sends the panels as the app holds them either way, so
    /// that a panel whose entry was refused or not written goes back where it was. One that asks for what is held is
    /// answered without a write.
    /// </summary>
    private void SetPanel(PanelEntry entry)
    {
        if (!entry.IsValid())
        {
            _log.Warning("A panel's place was not kept, since it names no panel or corner, or a share outside 0 to 1");
        }
        else if (!OverlayPanels.Kept(_settings).Contains(entry))
        {
            if (_store.Update(settings => OverlayPanels.With(settings, entry)) is { } changed)
            {
                _settings = changed;
                _log.Info(string.Create(CultureInfo.InvariantCulture, $"The {entry.Panel} panel's place or switch was kept"));
            }
            else
            {
                _log.Warning("A panel's place was not kept, since the settings can't be written");
            }
        }

        _pipe?.Send(OverlayPanels.Message(_settings));
    }

    /// <summary>
    /// On the dispatcher: the speaking voice loaded, so that a window is told it is held when the silent mode was
    /// switched on while it loaded.
    /// </summary>
    private void SpeakingVoiceLoaded()
    {
        if (_settings.SilentMode)
        {
            _pipe?.Send(SettingsShown());
        }
    }

    /// <inheritdoc/>
    public bool PlacesNeedUpdate => _placesNeedUpdate;

    /// <summary>
    /// Opens the settings window, as the tray's "Settings…" and the named event of a second start ask, without
    /// activating it while the game has the focus (GAME-20), since a second start may come while the game is in front, as
    /// from a shortcut's own Windows hotkey.
    /// </summary>
    public void OpenSettings() => PostUnlessStopped(() =>
    {
        if (OpenSettingsWindow() is { } behind)
        {
            _log.Info(behind);
        }
    });

    /// <summary>
    /// On the dispatcher: opens the settings window, activated unless the game has the focus (GAME-20). Then a connected
    /// UI is sent <c>showSettingsBehind</c>, since a start with <c>--no-activate</c> never reaches a running UI, and
    /// none is started with it and sent <c>showSettingsBehind</c> as one connects, in case one was running but not
    /// connected. Nothing is opened while an update is applied. Says what was done while the game has the focus, for
    /// the log, else null.
    /// </summary>
    private string? OpenSettingsWindow()
    {
        if (!_keyboard.GameHasFocus())
        {
            _ = OpenUi(overlay: false);
            return null;
        }

        if (_applyingUpdate)
        {
            return null;
        }

        if (_uiConnected && _pipe is { } pipe)
        {
            pipe.Send(new AppMessage.ShowSettingsBehind());
            return "The UI was asked to open the settings window without the focus, since the game has it";
        }

        if (!OpenUi(overlay: false, page: null, activate: false))
        {
            return null;
        }

        _behindAsked = true;
        return "The UI was started to open the settings window without the focus, since the game has it";
    }

    /// <summary>
    /// Opens the settings window at <paramref name="page"/>: a connected UI is sent the <c>showPage</c>, and none is
    /// started with the page's and section's arguments and sent the <c>showPage</c> as it connects (docs/app-pipe.md
    /// "The Settings"), so that a tray item can open a page at its section.
    /// </summary>
    public void OpenSettingsAt(AppMessage.ShowPage page) => PostUnlessStopped(() =>
    {
        if (_uiConnected)
        {
            _pipe?.Send(page);
            return;
        }

        if (OpenUi(overlay: false, page))
        {
            _pageAsked = page;
        }
    });

    /// <summary>
    /// On the dispatcher, once the pipe runs: opens the settings window by itself while the player has not seen it
    /// (docs/app-pipe.md "The Settings"), as "Settings…" opens it, and without activating it while the game has the
    /// focus (GAME-20).
    /// </summary>
    private void OpenForFirstStart()
    {
        if (_settings.SetupSeen)
        {
            return;
        }

        var activate = !_keyboard.GameHasFocus();
        if (OpenUi(overlay: false, page: null, activate))
        {
            _behindAsked = !activate;
            _log.Info(activate ? "The settings window was opened for the first start" : "The settings window was opened for the first start, without the focus, since the game has it");
        }
    }

    /// <inheritdoc/>
    public bool OverlayOn => _overlayOn;

    /// <inheritdoc/>
    public void ToggleOverlay() => PostUnlessStopped(() =>
    {
        SetOverlay(!_overlayOn);
        SendSettings();
    });

    /// <inheritdoc/>
    public void OverlayHotkeyPressed() => PostUnlessStopped(() =>
    {
        // Only the overlay takes a press, and it runs only while the switch is on and the game runs. The press gave this
        // process the right to take the foreground; it is passed to the pipe's client, only when this app started it as
        // the UI, so that the UI can open its interactive mode (GAME-24). Each step is logged, with no detail of the game
        // or the PC, so that the log says where a press that opened nothing stopped (DATA-5).
        var dropped = !_overlayOn ? "the overlay is switched off"
            : !_uiConnected || _pipe is null ? "the UI is not connected"
            : !_detection.IsRunning ? "the game is not seen running"
            : null;
        if (dropped is not null || _pipe is not { } pipe)
        {
            _log.Info($"The overlay's hotkey was pressed, and the press was dropped, since {dropped ?? "the UI is not connected"}");
            return;
        }

        var notPassed = pipe.ClientProcess is { } client ? _launcher.PassTheFront(client) : "the UI's process is not known";
        _log.Info(notPassed is null
            ? "The overlay's hotkey was pressed, and the UI was passed the foreground"
            : $"The overlay's hotkey was pressed, and the UI was not passed the foreground, since {notPassed}");
        _pressesUnanswered = Math.Min(_pressesUnanswered + 1, MaxPressesUnanswered);
        pipe.Send(new AppMessage.OverlayHotkeyPressed());
    });

    /// <summary>
    /// On the dispatcher: logs what a press of the overlay's hotkey did in the UI, which keeps no log of its own, in the
    /// app's words, only in answer to a press sent and not yet answered, so that a client can't fill the log; one
    /// unasked for is dropped without a line. A value outside the fixed set never gets here, since the converter
    /// refuses it, and the switch's last arm is there only for the compiler.
    /// </summary>
    private void LogHotkeyOutcome(ModeOutcome outcome)
    {
        if (_pressesUnanswered == 0)
        {
            return;
        }

        _pressesUnanswered--;
        _log.Info(HotkeyOutcomeWords(outcome));
    }

    private static string HotkeyOutcomeWords(ModeOutcome outcome) => outcome switch
    {
        ModeOutcome.Opened => "The overlay's interactive mode opened",
        ModeOutcome.Closed => "The overlay's interactive mode closed",
        ModeOutcome.OverlayNotShown => "The overlay's hotkey was ignored by the UI, since the overlay is not shown",
        ModeOutcome.BackdropNotShown => "The overlay's interactive mode closed again at once, since its backdrop did not show",
        ModeOutcome.FrontNotTaken => "The overlay's interactive mode closed again at once, since Windows did not give the overlay the front",
        ModeOutcome.FrontNotWatched => "The overlay's hotkey was ignored by the UI, since it could not watch which window is in front, so that the overlay is not shown",
        _ => "The UI sent an outcome of the overlay's hotkey that is not known",
    };

    /// <summary>
    /// On the dispatcher: turns the overlay's switch to <paramref name="wanted"/> (docs/overlay.md "The Switch"): written
    /// first, then the hotkey registered or let go, and the UI started for the game or told. A switch that can't be
    /// written is left as it was, and logged.
    /// </summary>
    private void SetOverlay(bool wanted)
    {
        if (wanted == _overlayOn)
        {
            return;
        }

        if (_store.Update(settings => settings with { Overlay = wanted }) is not { } changed)
        {
            _log.Warning("The overlay's switch was left as it was, since the settings can't be written");
            return;
        }

        _settings = changed;
        _overlayOn = wanted;
        _uiStartedAgain = false;
        _log.Info(wanted ? "The overlay was switched on" : "The overlay was switched off");
        if (_trayReady && _overlayHotkey.Switch(wanted, _settings) is { } letGo)
        {
            _settings = letGo;
        }

        FollowGame();
        ShowTooltip();
        SendSetupState();
    }

    /// <summary>
    /// The overlay's state now: the switch, and the game's process ID while it runs and the switch is on, which the UI
    /// only compares with the foreground window's (GAME-14).
    /// </summary>
    private AppMessage.OverlayState OverlayStateNow() =>
        new(_overlayOn, _overlayOn && _detection.IsRunning ? _detection.ProcessId : null);

    /// <summary>
    /// On the dispatcher: a connected UI is sent the overlay's state; with none, the UI is started for the overlay
    /// while the switch is on and the game runs, so that the overlay's process lives with the game's.
    /// </summary>
    private void FollowGame()
    {
        WatchEarnings();
        var state = OverlayStateNow();
        if (_uiConnected)
        {
            _pipe?.Send(state);
            SendStageNow();
            SendReadingsNow();
        }
        else if (state.ProcessId is not null)
        {
            OpenUi(overlay: true);
        }
    }

    /// <summary>
    /// Starts the UI executable, for its overlay alone or its window; false, logged, when it could not be. None is started
    /// while an update is applied, which waits for the UI to end.
    /// </summary>
    private bool OpenUi(bool overlay, AppMessage.ShowPage? page = null, bool activate = true, AppMessage.ShowReport? report = null)
    {
        if (_applyingUpdate)
        {
            return false;
        }

        if (_launcher.OpenUi(overlay, page, activate, report) is not { } failure)
        {
            return true;
        }

        _log.Warning($"The UI executable could not be started: {failure}");
        return false;
    }

    /// <summary>
    /// On the dispatcher: a UI connected. It is sent the settings, the app's state and whether the overlay is shown, so
    /// that its windows show what the app holds.
    /// </summary>
    private void UiConnected()
    {
        _uiConnected = true;
        _appStateSent = null;
        _setupStateSent = null;
        _gameDataSent = null;
        _telemetrySent = null;
        _voiceSent = null;
        _muteKeySetup.Connected();
        _playbackChoice.Connected();
        _microphoneChoice.Connected();
        _phraseList.Connected();
        _overlayHotkey.Connected();
        SendSettings();
        SendDevices(_playbackChoice);
        SendDevices(_microphoneChoice);
        SendAppState();
        SendSetupState();
        SendGameData();
        SendVoiceState();
        _pipe?.Send(OverlayStateNow());
        _pipe?.Send(OverlayPanels.Message(_settings));
        SendStageNow();
        WatchEarnings();
        SendReadingsNow();
        if (_pageAsked is { } page)
        {
            _pageAsked = null;
            _pipe?.Send(page);
        }

        if (_behindAsked)
        {
            _behindAsked = false;
            _pipe?.Send(new AppMessage.ShowSettingsBehind());
        }

        if (_reportAsked is { } report)
        {
            _reportAsked = null;
            _pipe?.Send(report);
        }

        _windowActions.WindowConnected();
        _buttonPicks.ConnectionChanged();

        // A UI that connects while an update waits for the UI to end is asked to close too.
        if (_applyingUpdate)
        {
            _pipe?.Send(new AppMessage.CloseUi());
        }
    }

    /// <summary>
    /// On the dispatcher: the UI went, and its overlay with it. While the switch is on and the game runs, the UI is
    /// started again, once until the game or the switch changes, since a UI that went as the game started again was told
    /// of the game as it ended, and one that keeps failing is not started without end.
    /// </summary>
    private void UiDisconnected()
    {
        _uiConnected = false;
        _pressesUnanswered = 0;
        WatchEarnings();
        _windowActions.WindowGone();
        _downloadOffers.WindowGone();
        _buttonPicks.ConnectionChanged();
        if (!_uiStartedAgain && OverlayStateNow().ProcessId is not null)
        {
            _uiStartedAgain = true;
            OpenUi(overlay: true);
        }
    }

    /// <inheritdoc/>
    public void OpenDataFolder() => PostUnlessStopped(() => _launcher.OpenFolder(_folder));

    /// <inheritdoc/>
    public void OpenReport() => PostUnlessStopped(() => ShowReport(new AppMessage.ShowReport(Unplaced: false)));

    /// <inheritdoc/>
    public void OpenLabelling() => PostUnlessStopped(() => ShowReport(new AppMessage.ShowReport(Unplaced: true)));

    /// <summary>
    /// On the dispatcher: opens the report window at the page <paramref name="show"/> asks for, with the overlay on or off
    /// (docs/report-window.md). A connected UI is sent the <c>showReport</c>; none is started with the
    /// report window, and sent the <c>showReport</c> as it connects, since a UI already running but not connected opens
    /// its settings window for the second start.
    /// </summary>
    private void ShowReport(AppMessage.ShowReport show)
    {
        if (_uiConnected)
        {
            _pipe?.Send(show);
            return;
        }

        _reportAsked = OpenUi(overlay: false, report: show) ? show : null;
    }

    /// <summary>
    /// Starts serving the pipe the UI process talks to. A pipe of its name made first by another process is logged, and
    /// the app goes on without one, so that the recording never depends on the UI (docs/app-pipe.md "The Pipe").
    /// </summary>
    private void StartPipe()
    {
        try
        {
            _pipe?.Start();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            _log.Error("The pipe for the UI could not be made, so the app runs without it", e);
        }
    }

    /// <summary>
    /// On the dispatcher: a message the UI sent after its hello (docs/app-pipe.md "On the Dispatcher"). A switch
    /// expression, so that a message added to <see cref="UiMessage"/> and not handled here fails the build.
    /// </summary>
    private void PipeReceived(UiMessage message)
    {
        Action handle = message switch
        {
            // A window that asks for what is already held, as one that raced the tray's change, is only answered.
            UiMessage.SetCallouts { On: var on } when on == _settings.Callouts => SendSettings,
            UiMessage.SetCallouts { On: var on } => () => SetCallouts(_ => on),
            UiMessage.SetDebriefs { On: var on } when on == _settings.Debriefs => SendSettings,
            UiMessage.SetDebriefs { On: var on } => () => SetDebriefs(_ => on),
            UiMessage.SetRemarks { On: var on } when on == _settings.Remarks => SendSettings,
            UiMessage.SetRemarks { On: var on } => () => SetRemarks(_ => on),
            UiMessage.SetSilentMode { On: var on } when on == _settings.SilentMode => SendSettings,
            UiMessage.SetSilentMode { On: var on } => () => SetSilentMode(on),
            UiMessage.SetPlaybackDevice { Id: var id } => () => SetPlaybackDevice(id),
            UiMessage.SetMicrophone { Id: var id } => () => SetMicrophone(id),
            UiMessage.MakeClips => _speakingActions.MakeClips,
            UiMessage.TestSpeech => _speakingActions.TestSpeech,
            UiMessage.KeyChanged { Service: var service } => () => KeyChanged(service),
            UiMessage.UpdateGameData => _gameDataUpdate.Start,
            UiMessage.ListPhrases => _phraseList.Asked,
            UiMessage.SetOverlayHotkey { Hotkey: var hotkey } => () => SetOverlayHotkey(hotkey),

            UiMessage.SetupSeen => MarkSetupSeen,
            UiMessage.SetPanel panel => () => SetPanel(panel.ToEntry()),

            UiMessage.SetStartWithWindows { On: var on } => () => ChangeStartWithWindows(on),
            UiMessage.SetOverlay { On: var on } => () =>
            {
                SetOverlay(on);
                SendSettings();
            },
            UiMessage.SetGameFolder { Folder: var folder } => () => SetGameFolder(folder),
            UiMessage.CancelAction { Id: var id } => () => _windowActions.Cancel(id),
            UiMessage.WindowClosed => _windowActions.WindowGone,
            UiMessage.OfferDownloads => _downloadOffers.Offer,
            UiMessage.StartDownloads { OfferId: var offer } => () => _downloadOffers.Start(offer),
            UiMessage.PickButton { Mode: var mode } => () =>
            {
                _buttonPicks.Pick(mode, _pipe?.ClientProcess);

                // A pick holds the buttons, so "Try voice again" is not offered while it runs.
                SendVoiceState();
            },
            UiMessage.ClearButton { Mode: var mode } => () => ClearButton(mode),
            UiMessage.SetMuteKey { Key: var key } => () => SetMuteKey(key),
            UiMessage.SendMuteKey => () => _muteKeySetup.Start(ActionKind.SendMuteKey, _settings),
            UiMessage.TestMuteKey => () => _muteKeySetup.Start(ActionKind.TestMuteKey, _settings),

            // Taken only while the tray offers it too, so that a window's stale button loads nothing.
            UiMessage.TryVoiceAgain when OffersVoiceAgain => TryVoiceNow,
            UiMessage.TryVoiceAgain => SendVoiceStateAgain,
            UiMessage.SwitchOnTelemetry => _telemetrySwitch.Start,
            UiMessage.ListConversation => SendConversation,
            UiMessage.AskTyped { Text: var text } => () => AskTyped(text),
            UiMessage.AskReport { Period: var period } => () => _reportAsks.Ask(period),
            UiMessage.ListUnplaced => _unplacedAsks.List,
            UiMessage.SetLabel { Listing: var listing, Id: var id, Choice: var choice } => () => _unplacedAsks.Label(listing, id, choice),
            UiMessage.HotkeyOutcome { Outcome: var outcome } => () => LogHotkeyOutcome(outcome),
            UiMessage.ListNotes => _notesAsks.List,
            UiMessage.EraseNote { Index: var index, Note: var note } => () => _notesAsks.Erase(index, note),
            UiMessage.EraseAllNotes => _notesAsks.EraseAll,

            // A hello after the handshake asks for nothing.
            UiMessage.Hello => () => { },
        };
        handle();
    }

    /// <summary>
    /// Posts an item the tray, a timer, the watcher, an utterance or the pipe asks for, which does nothing once the
    /// shutdown's first step has run (docs/app.md "Shutting Down"), so that nothing is switched on or carried out during it.
    /// </summary>
    private void PostUnlessStopped(Action action) => _dispatcher.Post(() =>
    {
        if (!_shutdown.Stopped)
        {
            action();
        }
    });

    /// <inheritdoc/>
    public void Quit() => _ = ShutdownAsync();

    /// <inheritdoc/>
    public void EndSession() => ShutdownAsync().Wait(AppShutdown.EndSessionWait);

    /// <summary>
    /// Stops the app, whichever way it ended (docs/app.md "Shutting Down"); the steps run once, and a second
    /// call waits for the same ones.
    /// </summary>
    public Task ShutdownAsync() => _shutdown.ShutdownAsync();

    public void Dispose()
    {
        _events?.Dispose();
        _pipe?.Dispose();
        _windowActions.Dispose();
        _modelDownloader.Dispose();
        _placesWatcher?.Dispose();
        _settingsWatcher?.Dispose();
        _pushToTalk.Dispose();
        _collections.Dispose();
        _debriefs.Dispose();
        _reportAsks.Dispose();
        _unplacedAsks.Dispose();
        _notesAsks.Dispose();
        _speaker.Dispose();
        _commands.Dispose();
        _followUps.Dispose();
        _actions.Dispose();
        _connection.Dispose();
        _storeStop.Cancel();
        _storeQueries.Dispose();
        _storeFill?.Dispose();
        _storeStop.Dispose();
        foreach (var subscription in _readingSubscriptions)
        {
            subscription.Dispose();
        }

        _updater?.Dispose();
        _shutdown.Dispose();
    }

    /// <summary>The informational version the build stamped, <c>0.4.0+&lt;sha&gt;</c>, read from a generated constant, not an attribute.</summary>
    private static string Version() => BuildVersion.Informational;

    /// <summary>
    /// Plays what the player hears for an utterance (docs/voice-callouts.md "What the Player Hears"): the tone for a
    /// command sent, and the reply's clip for the rest, through the speaker's queue, which stands a system sound in for
    /// a clip that is missing.
    /// </summary>
    private void Reply(Reply reply) =>
        _speaker.Say(reply.Value is Sent ? new ToneSaying() : new ClipSaying(reply.Clip, Ended: reply.Value is Question question ? question.Ended : null));

    /// <summary>
    /// A press that came to nothing: "Too long." for a clip cut at 15 seconds, and "Can't mute the chat." for a refused
    /// mute (docs/voice-callouts.md "What the Player Hears"). The button is still held, so the speaker plays it at the
    /// release.
    /// </summary>
    private void Dropped(PressDropped why) =>
        _speaker.Say(new ClipSaying(why == PressDropped.TooLong ? ClipTable.TooLong : ClipTable.CantMute));

    /// <summary>
    /// One line of <c>Game.log</c>, on the dispatcher, matched once: the recorder's input goes to the recorder, the
    /// callouts' feed and the debriefs, in that order, so that the trip has followed a quantum target before its fuel is
    /// checked; and a build named is compared with the store of places.
    /// </summary>
    private void LogLine(GameLogEvent line)
    {
        if (LedgerInput.Log(line) is { } input)
        {
            Record(input);
            _debriefs.Took(input);
        }

        if (line.Kind == GameLogKind.PlayerDied)
        {
            _situation.Died(line.Time);
        }

        // The setup's wait for the service's answer runs from the join, since it answers only once the player is loaded in.
        if (line.Kind == GameLogKind.JoinedServer)
        {
            _telemetrySetup.JoinedServer();
        }

        _moments.Take(line);
        if (line is BuildNamedLine named && named.Build != _gameBuild)
        {
            _gameBuild = named.Build;
            SendAppState();
        }

        switch (line)
        {
            case QuantumTargetedLine { Destination: not null } target:
                // The trip fuel panel's reading of the last target ends; this one's check, if any, comes after.
                foreach (var reading in _readings.Targeted())
                {
                    SendVoice(reading);
                }

                _ = _tripFuel.Targeted(target.Time);
                break;
            case RouteCalculatedLine route:
                _ = _tripFuel.Routed(route.Time);
                break;
            case BuildNamedLine build when _detection.Install?.Channel is { } channel:
                PlacesChanged(_places.GameBuild(channel, build.Build));
                break;
        }
    }

    /// <summary>
    /// One input to the recorder, then to the callouts' feed, which hands it to the current trip, and to the contracts
    /// held and the log's moments held, so that all see the same game. The feed passes on only what changed, so <see cref="CalloutClock"/> lets time
    /// pass for the rules.
    /// </summary>
    private void Record(GameEvent input)
    {
        _recorder.Take(input);
        _feed.Take(input);
        _contracts.Take(input);
        _moments.Take(input);
    }

    /// <summary>Feeds the callouts' rules, and queues each callout due, checked again before it plays.</summary>
    private void Callout(CalloutInput input)
    {
        // The situation's fuel low follows the same minutes as the callouts.
        if (input is HydrogenMinutes minutes)
        {
            _situation.Hydrogen(minutes.Time, minutes.Minutes);
        }

        foreach (var clip in _callouts.Take(input))
        {
            _log.Info($"The callout {clip} is due");
            _speaker.Say(new ClipSaying(clip, SpeechPriority.Callout, () => _callouts.StillDue(clip)));
        }

        // The overlay's readings follow the same input (docs/overlay.md "The Readings").
        foreach (var reading in _readings.Take(input))
        {
            SendVoice(reading);
        }

        // The callouts' clock lets time pass for the moments too.
        if (input is CalloutTick tick)
        {
            TickMoments(tick.Time);
        }
    }

    /// <summary>
    /// On the dispatcher, each second while the stream is up: what the game shows goes to the moments' watch, and the
    /// stops of earlier losses are derived for this session if they were not (docs/voice-callouts.md "Mags's Moments").
    /// </summary>
    private void TickMoments(DateTimeOffset at)
    {
        var now = _momentNow(at);
        _momentTrouble = now.Trouble;
        _momentAway = !now.InUniverse;
        _lossStops.Follow(at, now.Session, _places.Index);
        TakeMoment(new MomentTick(at, now));
    }

    /// <summary>
    /// On the dispatcher: one input to the moments' watch. A moment opened runs its exchange off the dispatcher, with a
    /// token that ends as a player's exchange does, and is checked again before its remark plays; one dropped is logged
    /// with the rule that dropped it, never which (DATA-19).
    /// </summary>
    private void TakeMoment(MomentInput input)
    {
        foreach (var due in _momentWatch.Take(input))
        {
            if (due.DroppedBy is { } rule)
            {
                _log.Info($"A moment was dropped, since {MomentWatch.Words(rule)}");
                continue;
            }

            var exchange = _commands.MomentExchange();
            _ = Task.Run(() => _remarks.OpenAsync(due.Moment, RemarkStillDue, exchange), CancellationToken.None);
        }
    }

    /// <summary>
    /// Whether a remark is still to be played, asked on the speaker's thread just before it plays: in the universe and
    /// not in trouble at the last tick, and the remarks switched on and not muted (docs/voice-callouts.md "When He Never
    /// Speaks"). The settings are volatile and the mute is read under the callouts' lock, so that the speaker's thread
    /// sees a change at once.
    /// </summary>
    private bool RemarkStillDue() => !_momentAway && !_momentTrouble && RemarksWanted;

    /// <summary>
    /// On the dispatcher: sends the overlay's readings now, none included, as a UI connects or the overlay's state is
    /// sent, since the UI starts afresh with each game (docs/overlay.md "The Readings").
    /// </summary>
    private void SendReadingsNow()
    {
        foreach (var reading in _readings.Now())
        {
            SendVoice(reading);
        }

        SendVoice(_earnings.Now);
    }

    /// <summary>
    /// On the dispatcher: the earnings panel's reading is worked out while a UI is connected with the overlay on and the
    /// game runs, so that the ledger is read for nobody otherwise (docs/overlay.md "Earnings").
    /// </summary>
    private void WatchEarnings() => _earnings.Watching = _uiConnected && _overlayOn && _detection.IsRunning;

    /// <summary>
    /// Hands an utterance no fixed phrase matched to the LLM, off the dispatcher, with the token the command runner ends
    /// its exchange by; a failure is logged by its type. Its end is posted back, so that "cancel" knows none is in flight,
    /// and it runs even when the token is cancelled first, so that its end is posted all the same.
    /// </summary>
    private void Ask(Unmatched utterance, CancellationToken exchange)
    {
        _waitingOn = exchange;
        SendStage(new VoicePanelStage.WaitingForAnswer());
        TakeMoment(new MomentExchange(DateTimeOffset.UtcNow, InFlight: true));
        _ = Task.Run(() => AskAsync(utterance, exchange), CancellationToken.None);
    }

    /// <summary>On the dispatcher: an exchange of the player's ended, which the voice panel and the command runner stop waiting on, and the moments count from.</summary>
    private void ExchangeEnded(CancellationToken exchange)
    {
        StopWaiting(exchange);
        _commands.ExchangeDone(exchange);
        TakeMoment(new MomentExchange(DateTimeOffset.UtcNow, InFlight: false));
    }

    private async Task AskAsync(Unmatched utterance, CancellationToken exchange)
    {
        try
        {
            await (utterance.ReleasedAt is { } releasedAt
                ? _answers.AskAsync(utterance.Text, releasedAt, exchange)
                : _answers.AskAsync(utterance.Text, exchange));
        }
        catch (Exception e)
        {
            _log.Error("An exchange failed", e);
        }
        finally
        {
            PostUnlessStopped(() => ExchangeEnded(exchange));
        }
    }

    /// <summary>
    /// On the dispatcher: a press listens, so that the voice panel shows it with what the chat hears, and waits on no
    /// exchange any longer, since the press ends it (docs/overlay.md "The Voice Panel").
    /// </summary>
    private void Listening(PushToTalkMode mode, ChatHearing chat)
    {
        _waitingOn = null;
        SendStage(new VoicePanelStage.Listening(
            mode == PushToTalkMode.Private ? ButtonMode.Private : ButtonMode.Shared,
            chat switch
            {
                ChatHearing.Muted => ChatMuted.Muted,
                ChatHearing.NotMuted => ChatMuted.NotMuted,
                _ => ChatMuted.Open,
            }));
    }

    /// <summary>
    /// On the dispatcher: the button was let go, so the panel no longer listens, unless it already waits on an answer,
    /// since a clip recognised quickly may hand its text on before the release's stage is posted.
    /// </summary>
    private void ReleasedStage()
    {
        if (_waitingOn is null)
        {
            SendStage(RestStage());
        }
    }

    /// <summary>
    /// The stage once nothing more pressing is shown: speaking while the speaker still plays what it started, so that
    /// the panel fades only once the speech has ended, and idle otherwise.
    /// </summary>
    private VoicePanelStage RestStage() => _speaking ? new VoicePanelStage.Speaking() : new VoicePanelStage.Idle();

    /// <summary>On the dispatcher: the voice panel stops waiting, if it waits on <paramref name="exchange"/>.</summary>
    private void StopWaiting(CancellationToken exchange)
    {
        if (_waitingOn == exchange)
        {
            _waitingOn = null;
            SendStage(RestStage());
        }
    }

    /// <summary>
    /// On the dispatcher: a line the speaker started, as a line of the conversation; an answer's sentence ends the wait
    /// for it, since only the exchange waited on is answered.
    /// </summary>
    private void Spoken(SpokenLine line)
    {
        TakeMoment(new MomentSaid(DateTimeOffset.UtcNow));
        if (line.Kind == SpokenKind.Answer && _waitingOn is { } exchange)
        {
            StopWaiting(exchange);
        }

        AddLine(
            line.Kind switch
            {
                SpokenKind.Callout => ConversationKind.Callout,
                SpokenKind.Answer => ConversationKind.Answer,
                SpokenKind.Debrief => ConversationKind.Debrief,
                _ => ConversationKind.Clip,
            },
            line.Text);

        // Speaking is shown only where nothing more pressing is: a press listens over it, and a wait goes on through a
        // clip spoken meanwhile, after which the speaking shows if it goes on.
        _speaking = true;
        if (_stage is VoicePanelStage.Idle)
        {
            SendStage(new VoicePanelStage.Speaking());
        }
    }

    /// <summary>On the dispatcher: the speaker went quiet, so that the panel stops showing it speaking.</summary>
    private void SpeakerQuiet()
    {
        _speaking = false;
        if (_stage is VoicePanelStage.Speaking)
        {
            SendStage(new VoicePanelStage.Idle());
        }
    }

    /// <summary>
    /// On the dispatcher: sends a line of the conversation to a UI connected with the overlay on, with the next id and
    /// the local time of day; nothing of it is logged or written (DATA-19).
    /// </summary>
    private void AddLine(ConversationKind kind, string text)
    {
        var now = TimeOnly.FromDateTime(DateTime.Now);
        var line = new AppMessage.ConversationLine(++_lineId, kind, new TimeOnly(now.Hour, now.Minute, now.Second), ConversationHistory.Cut(text));
        _history.Add(line);
        SendVoice(line);
    }

    /// <summary>
    /// On the dispatcher: sends the whole history, as the conversation panel opens, only to a UI connected with the
    /// overlay on; one asked for with the overlay off is answered with none, so that no other window is sent it.
    /// </summary>
    private void SendConversation() =>
        _pipe?.Send(_overlayOn ? _history.Message : new AppMessage.Conversation([]));

    /// <summary>
    /// On the dispatcher: a question typed in the conversation panel (docs/overlay.md "Typed Questions"), taken only from
    /// a UI connected with the overlay on, and at most 500 characters, a longer or empty one refused (LOCAL-17). It is
    /// added to the history and handed to the command runner, which ends the exchange in flight and starts its own,
    /// matched against no phrase. Its text is never logged (DATA-19).
    /// </summary>
    private void AskTyped(string? text)
    {
        if (!_overlayOn)
        {
            _log.Info("A typed question was refused, since the overlay is off");
            return;
        }

        // The JSON may carry a null text, which is refused as an empty one; the bound is on the text kept, trimmed.
        var question = text?.Trim() ?? "";
        if (question.Length == 0)
        {
            _log.Info("A typed question was refused, since it is empty");
            return;
        }

        if (question.Length > UiMessage.LongestTypedQuestion)
        {
            _log.Info(string.Create(CultureInfo.InvariantCulture, $"A typed question was refused, since it is longer than {UiMessage.LongestTypedQuestion} characters"));
            return;
        }

        AddLine(ConversationKind.Typed, question);
        _commands.Typed(question);
    }

    /// <summary>
    /// Hands a typed question to the LLM, off the dispatcher, as an exchange without actions, with the token the command
    /// runner ends its exchange by. What it says goes to the speaker, and so to the history, as a spoken exchange's does
    /// (docs/overlay.md "Typed Questions"), and its end is posted back as a spoken exchange's is.
    /// </summary>
    private void AskTypedExchange(string text, CancellationToken exchange)
    {
        TakeMoment(new MomentExchange(DateTimeOffset.UtcNow, InFlight: true));
        _waitingOn = exchange;
        SendStage(new VoicePanelStage.WaitingForAnswer());
        _ = Task.Run(() => AskTypedAsync(text, exchange), CancellationToken.None);
    }

    private async Task AskTypedAsync(string text, CancellationToken exchange)
    {
        try
        {
            await _answers.AskTypedAsync(text, exchange);
        }
        catch (Exception e)
        {
            _log.Error("An exchange failed", e);
        }
        finally
        {
            PostUnlessStopped(() => ExchangeEnded(exchange));
        }
    }

    /// <summary>On the dispatcher: sends the voice panel's stage to a UI connected with the overlay on.</summary>
    private void SendStage(VoicePanelStage stage)
    {
        _stage = stage;
        SendVoice(new AppMessage.VoiceStage(stage));
    }

    /// <summary>
    /// On the dispatcher: sends the stage now, unless it is idle, as a UI connects or the overlay's state is sent, so that
    /// an overlay that comes during a press or a wait shows it.
    /// </summary>
    private void SendStageNow()
    {
        if (_stage is not VoicePanelStage.Idle)
        {
            SendVoice(new AppMessage.VoiceStage(_stage));
        }
    }

    /// <summary>
    /// Sends what the overlay's panels show only to a UI connected with the overlay on, so that no other window is sent
    /// what voice heard and said or the readings (docs/overlay.md "The Voice Panel" and "The Readings").
    /// </summary>
    private void SendVoice(AppMessage message)
    {
        if (_uiConnected && _overlayOn)
        {
            _pipe?.Send(message);
        }
    }

    /// <summary>
    /// Works the tooltip out on the dispatcher, for a change raised on another thread, so that the state it reads stays
    /// on the dispatcher and the tooltips reach the tray in the order of the changes (docs/app.md "The Tray Icon").
    /// </summary>
    private void PostTooltip() => _dispatcher.Post(ShowState);

    /// <summary>
    /// On the dispatcher: shows the state in the tray's tooltip, and sends a connected UI the app's state when it changed,
    /// for the overlay's reading (docs/app-pipe.md "The Overlay").
    /// </summary>
    private void ShowState()
    {
        CheckOverlayHotkey();
        ShowTooltip();
        SendAppState();
        SendSetupState();
    }

    /// <summary>
    /// On the dispatcher: sends a connected UI the setup's state, unless it was the last one sent; worked out only for
    /// a connected UI, since it reads the disk (docs/app-pipe.md "The Settings").
    /// </summary>
    private void SendSetupState()
    {
        if (!_uiConnected)
        {
            return;
        }

        var state = _setupCheck.State(
            _settings,
            placesDone: _places.Index is not null && !_places.NeedsUpdate,
            telemetryDone: _telemetrySetup.Last is { IsOn: true });
        if (state == _setupStateSent)
        {
            return;
        }

        _setupStateSent = state;
        _pipe?.Send(state);
    }

    /// <summary>
    /// On the dispatcher: the window opened while the setup was not seen has closed, so the app writes
    /// <c>setupSeen</c>, and opens the window by itself no more. A write that fails is logged, and the window opens at
    /// the next start again.
    /// </summary>
    private void MarkSetupSeen()
    {
        if (_settings.SetupSeen)
        {
            return;
        }

        if (_store.Update(settings => settings with { SetupSeen = true }) is { } changed)
        {
            _settings = changed;
            _log.Info("The first start's settings window was seen");
        }
        else
        {
            _log.Warning("The first start's window was not marked seen, since the settings can't be written");
        }

        SendSetupState();
    }

    /// <summary>On the dispatcher: sends a connected UI the app's state, unless it was the last one sent.</summary>
    private void SendAppState()
    {
        if (!_uiConnected)
        {
            return;
        }

        // The game's start or end changes the bindings the mute keys and the phrases are checked against. Each is sent
        // only when it holds something new, and before the state's own check, since a state of a ledger problem stays
        // the same as the game starts or ends.
        SendBindingLists();
        var state = new AppMessage.AppState(Status() switch
        {
            Recording { Channel: var channel } => new AppActivity.Recording(channel, _gameBuild),
            LedgerProblem => new AppActivity.LedgerProblem(),
            Idle => new AppActivity.Waiting(),
        });
        if (state == _appStateSent)
        {
            return;
        }

        _appStateSent = state;
        _pipe?.Send(state);
    }

    /// <summary>
    /// The tooltip: the app's state, voice's on a second line with its notes (<see cref="VoiceStatus.Line"/>,
    /// docs/voice.md "The App's States"), then the store of places' note and the update feed's, each when there is one.
    /// </summary>
    private string Tooltip()
    {
        var line = _pushToTalk.Status.Line(_settings.SilentMode, _answerKeySet, _llm.KeyRefused, _speaker.ClipsMissing, _speaker.VoiceMissing, _microphone.PickedMissing);
        var text = $"{Status().Tooltip}\n{line}";

        // A problem the player can act on, before the notes, so that Windows' cut of a long tooltip takes it last.
        text = _telemetryOffShown ? $"{text}\n{TelemetryOffLine}" : text;
        text = _places.Note is { } places ? $"{text}\n{places}" : text;
        // The hotkey's note last, so that Windows' cut of a long tooltip takes it before the update's.
        text = _updateNote is { } update ? $"{text}\n{update}" : text;
        return _overlayHotkey.Note is { } hotkey ? $"{text}\n{hotkey}" : text;
    }

    /// <summary>The tooltip's line while the check finds telemetry off and the service has not answered.</summary>
    public const string TelemetryOffLine = "Telemetry: off (Settings, Game Telemetry)";

    /// <inheritdoc/>
    public bool OffersTelemetry => _telemetryMissing;

    /// <summary>On the dispatcher: shows the update feed's note once a look has ended, when it changed.</summary>
    private void ShowUpdateNote()
    {
        OfferUpdate();
        if (_updater?.Note != _updateNote)
        {
            _updateNote = _updater?.Note;
            ShowTooltip();
        }
    }

    /// <inheritdoc/>
    public string? UpdateOffered => _updateOffered;

    /// <inheritdoc/>
    public void ApplyUpdate() => PostUnlessStopped(BeginApply);

    /// <summary>
    /// On the dispatcher: the version the tray's "Update to" offers, while an update is downloaded, the game isn't
    /// running and none is being applied (INSTALL-11).
    /// </summary>
    private void OfferUpdate() =>
        _updateOffered = !_applyingUpdate && !_detection.IsRunning && _updater is { Looking: false, Downloaded: { } update }
            ? update.Version.ToNormalizedString()
            : null;

    /// <summary>
    /// On the dispatcher: the start's look downloaded an update. It is applied while the game still isn't running, unless
    /// a UI runs, as one that outlived the last background app with its window open: that UI may be in use, so the update
    /// is left to the tray's item.
    /// </summary>
    private void ApplyAtStart()
    {
        if (_detection.IsRunning)
        {
            return;
        }

        if (!SingleInstance.Released(_uiMutexName, TimeSpan.Zero))
        {
            _log.Info("The update downloaded waits for the tray's item, since a UI is running or its guard can't be opened");
            return;
        }

        BeginApply();
    }

    /// <summary>
    /// On the dispatcher: applies the update downloaded, at the start or on the tray's click, while the game isn't
    /// running. A connected UI is asked to close, and the UI's mutex waited for, off the dispatcher, for at most
    /// <see cref="UiCloseWait"/>; then the package is checked again, and the apply finished on the dispatcher.
    /// </summary>
    private void BeginApply()
    {
        // A look running may change the packages' folder, so the apply waits for the offer it brings back.
        if (_updater is not { } updater || _applyingUpdate || _detection.IsRunning || updater.Downloaded is null || updater.Looking)
        {
            return;
        }

        _applyingUpdate = true;
        OfferUpdate();
        if (_uiConnected)
        {
            _pipe?.Send(new AppMessage.CloseUi());
        }

        _ = Task.Run(async () =>
        {
            VelopackAsset? target = null;
            try
            {
                if (SingleInstance.Released(_uiMutexName, UiCloseWait))
                {
                    target = await updater.ReadyApplyAsync(CancellationToken.None);
                }
                else
                {
                    _log.Warning("The update was not applied, since the UI did not close");
                }
            }
            catch (Exception e)
            {
                _log.Error("Readying the update failed", e);
            }

            PostUnlessStopped(() => FinishApply(updater, target));
        }, CancellationToken.None);
    }

    /// <summary>
    /// On the dispatcher: starts Velopack's updater for <paramref name="target"/> and shuts the app down as "Quit" does, so
    /// that the updater applies the update once the app has exited and starts it again. A game started meanwhile, or no
    /// update readied, gives the apply up, and the tray offers it again.
    /// </summary>
    private void FinishApply(Updater updater, VelopackAsset? target)
    {
        if (target is not null)
        {
            if (_detection.IsRunning)
            {
                _log.Info("The update was not applied, since the game started");
                updater.CancelApply();
            }
            else if (updater.StartApply(target))
            {
                Quit();
                return;
            }
        }

        _applyingUpdate = false;
        OfferUpdate();
    }

    /// <summary>
    /// Whether the LLM's key is set, checked by the sender without reading it (<see cref="LlmSender.HasKey"/>), which logs
    /// a store Windows refuses by its error code alone.
    /// </summary>
    private bool AnswerKeySet()
    {
        if (_llm.HasKey())
        {
            return true;
        }

        _log.Info("Answers are off, since no Anthropic key is set or the keys can't be read");
        return false;
    }

    /// <summary>
    /// The window kept or deleted <paramref name="service"/>'s key in Credential Manager itself (DATA-25): a refusal of
    /// the key before is forgotten, whether answers are on is checked again, without reading the key, and the tray and
    /// the window's overview follow. A service the app does not know changes nothing.
    /// </summary>
    private void KeyChanged(string service)
    {
        if (!ApiKeys.Services.Contains(service, StringComparer.Ordinal))
        {
            _log.Info("The window said a key changed for a service the app does not know, so nothing changed");
            return;
        }

        // A fixed sentence, so that nothing a message carries is logged (docs/app-pipe.md "What Is Logged").
        _log.Info("The window kept or removed an API key");
        _llm.KeyChanged();
        _answerKeySet = AnswerKeySet();

        // The tooltip and, with a window connected, the setup's state.
        ShowState();
    }

    /// <summary>
    /// Loads voice, on the dispatcher, at the app's start, when the settings change and from "Try voice again"
    /// (docs/voice.md "Loading Voice"). The settings are read again, so that a button picked, a mute key or a playback
    /// device chosen meanwhile takes effect; a file that can't be read for now leaves the settings the app holds as they
    /// are. Voice already loaded with the same buttons stays as it is; with other buttons, push-to-talk is started again
    /// with them. The speaker and push-to-talk are started off the dispatcher, so that recording never waits for their
    /// models, and a call while they load is taken once that load ends.
    /// </summary>
    private void LoadVoice() => LoadVoice(settingsChanged: false);

    /// <param name="settingsChanged">
    /// Whether the settings' file changed, when a push-to-talk that failed is tried again only if its buttons changed,
    /// so that the app's own writes and the watcher's repeated events don't check the model's files again each time.
    /// </param>
    private void LoadVoice(bool settingsChanged)
    {
        // A pick holds the buttons, so the load waits for its end, which takes it.
        if (_voiceLoading || _buttonPicks.Picking)
        {
            _voiceAgain = true;
            return;
        }

        _voiceAgain = false;
        if (_store.Read() is { } read)
        {
            // A change made outside the app, as in an editor, reaches an open window too.
            var shown = SettingsShown();
            var panels = OverlayPanels.Kept(_settings);
            var device = _settings.PlaybackDevice;
            var microphone = _settings.Microphone;
            _settings = read;
            _settingsRetries = 0;
            CheckGameFolder();

            // A hotkey the file names that differs from the one held, as after an edit, is taken up as at the start,
            // and the one held checked against the bindings the folder set may have changed.
            if (_trayReady)
            {
                _settings = _overlayHotkey.SettingsRead(_settings);
                CheckOverlayHotkey();
            }

            // The overlay's switch changed in the file is followed as the tray's item is.
            if (_settings.Overlay != _overlayOn)
            {
                _overlayOn = _settings.Overlay;
                _uiStartedAgain = false;
                FollowGame();
                ShowTooltip();
                SendSetupState();
            }

            var shownNow = SettingsShown();
            if (shownNow != shown)
            {
                _pipe?.Send(shownNow);
            }

            if (!OverlayPanels.Same(panels, OverlayPanels.Kept(_settings)))
            {
                _pipe?.Send(OverlayPanels.Message(_settings));
            }

            SendBindingLists();
            if (read.PlaybackDevice != device)
            {
                SendDevices(_playbackChoice);
            }

            if (read.Microphone != microphone)
            {
                SendDevices(_microphoneChoice);
            }

            SendSetupState();
            CheckTelemetry();
        }
        else if (_settingsRetries++ < SettingsRetries)
        {
            // A file held for a moment, as by a scanner just after a write, is read again shortly, so that a change is
            // not missed for want of a second event.
            _ = Task.Delay(SettingsRetryWait).ContinueWith(_ => PostUnlessStopped(() => LoadVoice(settingsChanged)), TaskScheduler.Default);
        }

        _mute.Use(_settings.MuteKey);
        _output.Use(_settings.PlaybackDevice);
        _microphone.Use(_settings.Microphone);
        _callouts.Enabled = _settings.Callouts;
        _speaker.SetSilent(_settings.SilentMode);
        _answerKeySet = AnswerKeySet();
        var buttons = _settings.Buttons;
        if ((_pushToTalk.Status.IsReady || settingsChanged) && buttons == _voiceButtons)
        {
            ShowTooltip();
            return;
        }

        if (_pushToTalk.Status.IsReady)
        {
            _commands.ButtonsChanged();
        }

        _voiceLoading = true;
        _voiceButtons = buttons;

        // "Try voice again" is not offered while voice loads.
        SendVoiceState();
        _ = Task.Run(() =>
        {
            try
            {
                // The names first, so that a model loaded now is given its prompt as it loads.
                GiveSpeechNames();

                // The gate keeps the speaker's start and the shutdown's release apart, so that a load the release
                // overtakes starts nothing. Push-to-talk keeps its own start and exit apart, so that a start after the
                // shutdown's first step does nothing.
                lock (_voiceGate)
                {
                    if (!_voiceReleased)
                    {
                        _speaker.Start();
                        _pushToTalk.Start(buttons);
                    }
                }
            }
            catch (Exception e)
            {
                _log.Error("Loading voice failed", e);
            }

            _dispatcher.Post(VoiceLoaded);
        }, CancellationToken.None);
    }

    /// <summary>
    /// Gives the recogniser the universe's names of every channel's file now, off the dispatcher, so that its prompt
    /// holds them (docs/voice-commands.md "Matching"); the files are read only when one changed.
    /// </summary>
    /// <returns>Whether every file was read; a failure is logged by its type, and leaves the names as they were.</returns>
    private bool GiveSpeechNames()
    {
        try
        {
            lock (_namesGate)
            {
                var (names, whole) = _promptNames.Current();
                _recogniser.UseNames(names);
                return whole;
            }
        }
        catch (Exception e)
        {
            _log.Warning($"The universe's names can't be given to the speech model: {e.GetType().Name}");
            return false;
        }
    }

    /// <summary>
    /// A universe's file was written, by the update or by <c>game-data update</c>: its names are given on a worker, so
    /// that a new patch's names reach the prompt with no restart. A burst of the watcher's events is one read, and a read
    /// a file failed is made again up to three times, half a second apart, as the settings are. Nothing once the
    /// shutdown has begun.
    /// </summary>
    private void GiveSpeechNamesAgain()
    {
        if (_shutdown.Stopped || Interlocked.Exchange(ref _namesQueued, 1) == 1)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            Volatile.Write(ref _namesQueued, 0);
            for (var tries = 0; !GiveSpeechNames() && tries < SettingsRetries && !_shutdown.Stopped; tries++)
            {
                await Task.Delay(SettingsRetryWait).ConfigureAwait(false);
            }
        }, CancellationToken.None);
    }

    /// <summary>
    /// A load of voice ended, on the dispatcher: the tooltip shows voice ready or the failure, and a load asked for
    /// meanwhile is taken. A load that ended once the shutdown had begun does nothing.
    /// </summary>
    private void VoiceLoaded()
    {
        _voiceLoading = false;
        if (_shutdown.Stopped)
        {
            return;
        }

        ShowTooltip();
        if (_voiceAgain)
        {
            LoadVoice(settingsChanged: true);
        }
    }

    /// <summary>
    /// Opens the crew member's store, on the dispatcher as the app starts, before the universe's file is loaded into it;
    /// its history is built off the dispatcher once the file is loaded, so that it is loaded as the app starts
    /// (docs/crew-member-store.md "The Tables", docs/voice.md "Loading Voice"). A failure is logged by its type, and the app goes on without the store.
    /// </summary>
    private void OpenStore()
    {
        var path = Path.Combine(_folder, LedgerFile.FileName);
        _storeFill = new StoreFill(CrewStore.Open(), _ledgerRecords, () => FileStamp.Of(path), TimeZoneInfo.Local, () => _places.Index, () => _trip.Now, _dispatcher.Post, readings: _nowReadings, chartsDated: () => _places.ChartsDated, factions: _factions.Current, contracts: () => _contracts.Now, commands: _phraseList.Now);
    }

    private async Task BuildHistoryAsync(StoreFill fill)
    {
        try
        {
            _ = await fill.HistoryAsync(_storeStop.Token);
        }
        catch (OperationCanceledException) when (_storeStop.IsCancellationRequested)
        {
            // The app is shutting down; the store goes with it.
        }
        catch (Exception e)
        {
            _log.Error("Building the crew member's store failed", e);
        }
    }

    /// <summary>The game's folder in <see cref="GameFolders.Find"/>'s order: the running game's, the setting's, then the default.</summary>
    private GameInstall? GameFolder() => GameFolders.Find(null, () => _detection.Install, () => _settingFolder, _defaultGameFolder);

    /// <summary>The channel whose store of places the app loads: the game's folder's (<see cref="GameFolder"/>).</summary>
    private string PlacesChannel() => GameFolder()?.Channel ?? GameInstall.Live;

    /// <summary>After a change to the store of places or the game's build: the menu's flag, and the tooltip when the note changed.</summary>
    private void PlacesChanged(bool noteChanged)
    {
        _placesNeedUpdate = _places.NeedsUpdate;
        if (noteChanged)
        {
            ShowTooltip();
        }

        SendSetupState();
        SendGameData();
    }

    /// <summary>
    /// On the dispatcher: sends a connected UI the store of places' state for the Game Data page, the store's build
    /// against the game's, unless it was the last one sent.
    /// </summary>
    private void SendGameData()
    {
        if (!_uiConnected)
        {
            return;
        }

        var data = new AppMessage.GameDataState(_places.Channel, _places.Index?.Store.Build, _places.GameBuildNamed, _places.NeedsUpdate);
        if (data == _gameDataSent)
        {
            return;
        }

        _gameDataSent = data;
        _pipe?.Send(data);
    }

    private AppStatus Status() =>
        _writer.IsFailing ? new LedgerProblem() :
        _detection.IsRunning ? new Recording(_detection.Install?.Channel) : new Idle();

    /// <summary>
    /// Sets "Start with Windows" to <paramref name="wanted"/>, as the tray's item or the window asks (docs/app.md "The
    /// Tray Icon"). The Run key is written first, and the setting and the check mark change only once both it and the
    /// settings' file are written; a file that can't be written puts the Run key back, so that the two never disagree.
    /// A failure is logged without the path or the key's value, since the tray has no way to say it. A connected window
    /// is sent what was written, even when nothing was, so that a switch the app could not keep goes back.
    /// </summary>
    private void ChangeStartWithWindows(bool wanted)
    {
        if (wanted != _startsWithWindows)
        {
            ApplyStartWithWindows(wanted);
        }

        SendSettings();
    }

    private void ApplyStartWithWindows(bool wanted)
    {
        if (!_startup.Apply(wanted))
        {
            _log.Warning("Start with Windows was left as it was, since the Run key can't be changed");
            return;
        }

        if (_store.Update(settings => settings with { StartWithWindows = wanted }) is not { } changed)
        {
            _startup.Apply(!wanted);
            _log.Warning("Start with Windows was left as it was, since the settings can't be written");
            return;
        }

        _settings = changed;
        _startsWithWindows = wanted;
    }

    /// <summary>
    /// Reads the ledger once at the start, so that the recorder knows what it holds and the log says how many records were
    /// set aside (DATA-9). A ledger that can't be read is an empty one for the recorder, which only appends.
    /// </summary>
    private async Task<LedgerLoad> LoadLedgerAsync()
    {
        try
        {
            var load = await LedgerFile.ReadAsync(Path.Combine(_folder, LedgerFile.FileName), Task.Delay, CancellationToken.None);
            _log.Info($"The ledger holds {load.Records.Count} records, and {load.SetAside} were set aside");
            return load;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Warning($"The ledger can't be read: {e.GetType().Name}");
            return new LedgerLoad([], 0);
        }
    }
}
