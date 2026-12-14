using Mags.App;
using Mags.App.Native;
using Mags.Game;
using Mags.Game.Input;
using Mags.Game.Telemetry.Setup;
using Mags.Logging;
using Mags.Protocol;
using Mags.Tests.Game;
using Mags.Tests.Voice;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;
using Mags.Voice.Phrases;

namespace Mags.Tests.App;

public sealed class BackgroundAppTests : IDisposable
{
    /// <summary>What the fake launcher keeps for a start of the UI executable.</summary>
    private const string UiStarted = "(the UI)";
    private const string UiStartedForOverlay = "(the UI, for the overlay)";

    private readonly StringWriter _logText = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly FakeGameProcess _process = new();
    private readonly FakeTray _tray = new();
    private readonly FakeRunKey _key = new();
    private readonly List<string> _opened = [];
    private readonly List<string> _commands = [];
    private readonly FakeButtonReader _reader = new();
    private readonly FakeButtonPicker _picker = new();

    // The playback devices the app lists, made up, so that the test never asks Windows.
    private volatile IReadOnlyList<AudioDevice>? _devices =
    [
        new("{speakers}", "Speakers", IsDefault: true),
        new("{mixer}", "Mixer input", IsDefault: false),
    ];

    // The microphones the app lists, made up as well.
    private volatile IReadOnlyList<AudioDevice>? _microphones =
    [
        new("{headset}", "Headset", IsDefault: true),
        new("{desk}", "Desk microphone", IsDefault: false),
    ];

    private readonly FakeMicrophone _microphone = new();

    // Whether the UI's window is in front, for a pick of a button (DATA-26).
    private volatile bool _inFront = true;
    private readonly FakeGameKeyboard _keyboard = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-MARKERkey000000000000" } };
    // The voice knows an answer's words, so that one is spoken and not spelled out to nothing.
    private readonly FakeSynthesisLoader _voiceLoader = new(new Mags.Voice.Speaking.Lexicon(["mining", "made", "twelve"]), []);

    // Fails every request unless a test queues a response.
    private readonly FakeLlmClient _llm = new();
    private readonly AppLog _log;
    private readonly FakeLauncher _launcher;
    private readonly BackgroundApp _app;

    public BackgroundAppTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _launcher = new FakeLauncher(_opened, _commands);

        // The file too, since the app reads the settings again as it starts, so that the first start's window is seen.
        Directory.CreateDirectory(_folder);
        var settings = new Settings { StartWithWindows = false, SetupSeen = true };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        _app = Build(settings, _pipeName, AppEvents.Create(_showEvent));
    }

    /// <summary>An app over the test's fakes, with <paramref name="settings"/> and, when given, an updater.</summary>
    private BackgroundApp Build(Settings settings, string pipeName, AppEvents? events, Mags.Install.Updater? updater = null, HttpMessageHandler? downloads = null) => new(
        _log,
        settings,
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log),
        _process,
        new StartWithWindows(_key, @"C:\App\Mags.exe", _log),
        _tray,
        _launcher,
        _folder,
        new VoiceParts(_reader, _picker, _microphone, _keyboard, _speech, _ => { }, _keys, _output, _voiceLoader, _llm, downloads, _ => _inFront, Devices: () => _devices, Microphones: () => _microphones),
        pipeName,
        events,
        updater,
        _uiMutex,
        defaultGameFolder: Path.Combine(_folder, "no-game", "LIVE"));

    // The UI's single instance as this test's app knows it, so that a UI the developer runs plays no part.
    private readonly string _uiMutex = $@"Local\Mags.Tests.UI.{Guid.NewGuid():N}";

    private readonly string _pipeName = $"Mags.Tests.{Guid.NewGuid():N}";
    private readonly string _showEvent = $@"Local\Mags.Tests.Show.{Guid.NewGuid():N}";

    private readonly FakeAudioOutput _output = new();
    private readonly FakeSpeechLoader _speech = new();

    public void Dispose()
    {
        _app.Dispose();
        _logText.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_WithNoGame_IdlesWithTheWaitingTooltip()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _process.Calls >= 1);

        await Eventually(() => _tray.Tooltips[^1] == "Mags: waiting for the game\nVoice: no push-to-talk button is picked\nGame data: not built yet");

        await _app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RunAsync_AnUpdateFeedNotHttps_NotedOnItsOwnLineWithNoRequest()
    {
        using var feed = new Install.UpdateTestFeed();
        var host = new Install.FakeFeedHost();
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, UpdateFeed = "http://feed.example/mags/" };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(
            settings,
            $"Mags.Tests.{Guid.NewGuid():N}",
            events: null,
            new Mags.Install.Updater(feed.Locator, host, _log));

        var run = app.RunAsync();
        await Eventually(() => _tray.Tooltips.Count > 0 && _tray.Tooltips[^1].EndsWith("\nGame data: not built yet\nUpdate feed: not HTTPS", StringComparison.Ordinal));

        await app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Empty(host.Requests);
    }

    [Fact]
    public async Task RunAsync_AnUpdateDownloadedAtTheStart_AppliesItAndShutsDown()
    {
        using var feed = new Install.UpdateTestFeed();
        using var app = BuildWithUpdate(feed);

        // The app ends on its own, as at "Quit", once Velopack's updater was started.
        Assert.Equal(0, await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        var (_, arguments) = Assert.Single(feed.Process.Started);
        Assert.Contains("apply", arguments);
        Assert.Contains("Update 0.4.2 is applied once the app has exited", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("The app stopped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_TheGameRunsAtTheStart_OffersTheUpdateOnlyWhileItIsNotRunningAndAppliesNone()
    {
        using var feed = new Install.UpdateTestFeed();
        using var app = BuildWithUpdate(feed);
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null);
        var run = app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(t => t.StartsWith("Mags: recording (LIVE)\n", StringComparison.Ordinal)));
        Assert.Null(Commands.UpdateOffered);

        // The game stops: the update is downloaded, and offered, never applied, since it is not the start's.
        _process.Game = null;
        await Eventually(() => Commands.UpdateOffered == "0.4.2", TimeSpan.FromSeconds(20));
        Assert.Empty(feed.Process.Started);

        // The game starts again: the offer goes.
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null);
        await Eventually(() => Commands.UpdateOffered is null, TimeSpan.FromSeconds(20));

        await app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Empty(feed.Process.Started);
    }

    [Fact]
    public async Task RunAsync_AUiRunsAtTheStart_LeavesTheUpdateToTheTray()
    {
        using var feed = new Install.UpdateTestFeed();
        using var app = BuildWithUpdate(feed);
        using var ui = new HeldMutex(_uiMutex);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _logText.ToString().Contains("The update downloaded waits for the tray's item, since a UI is running", StringComparison.Ordinal));
        Assert.Equal("0.4.2", Commands.UpdateOffered);
        Assert.Empty(feed.Process.Started);

        await app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Command_ApplyUpdate_ClosesTheUiThenAppliesOnceItHasEnded()
    {
        using var feed = new Install.UpdateTestFeed();
        using var app = BuildWithUpdate(feed);
        using var ui = new HeldMutex(_uiMutex);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var pipe = await OpenUiAsync();
        await Eventually(() => Commands.UpdateOffered == "0.4.2");

        Commands.ApplyUpdate();

        // The UI is asked to close, and nothing is applied while it runs.
        Assert.IsType<AppMessage.CloseUi>(await ReadAsync(pipe));
        await Eventually(() => Commands.UpdateOffered is null);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Empty(feed.Process.Started);

        ui.Dispose();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Single(feed.Process.Started);
    }

    [Fact]
    public async Task Command_ApplyUpdate_TheUiNeverEnds_AppliesNothingAndOffersItAgain()
    {
        using var feed = new Install.UpdateTestFeed();
        using var app = BuildWithUpdate(feed);
        using var ui = new HeldMutex(_uiMutex);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => Commands.UpdateOffered == "0.4.2");

        Commands.ApplyUpdate();

        await Eventually(() => _logText.ToString().Contains("The update was not applied, since the UI did not close", StringComparison.Ordinal), BackgroundApp.UiCloseWait * 2);
        await Eventually(() => Commands.UpdateOffered == "0.4.2");
        Assert.Empty(feed.Process.Started);

        await app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Command_ApplyUpdate_TheGameStartsWhileTheUiCloses_AppliesNothing()
    {
        using var feed = new Install.UpdateTestFeed();
        using var app = BuildWithUpdate(feed);
        using var ui = new HeldMutex(_uiMutex);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => Commands.UpdateOffered == "0.4.2");

        Commands.ApplyUpdate();
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null);
        await Eventually(() => _tray.Tooltips.Any(t => t.StartsWith("Mags: recording (LIVE)\n", StringComparison.Ordinal)));
        ui.Dispose();

        await Eventually(() => _logText.ToString().Contains("The update was not applied, since the game started", StringComparison.Ordinal));
        Assert.Empty(feed.Process.Started);
        Assert.Null(Commands.UpdateOffered);

        await app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    /// <summary>An app on this test's pipe, whose settings name a feed folder with 0.4.2, above the install's 0.4.1.</summary>
    private BackgroundApp BuildWithUpdate(Install.UpdateTestFeed feed)
    {
        feed.WriteFolder(new Install.FeedEntry("0.4.2", Install.UpdateTestFeed.Bytes(4096)));
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, UpdateFeed = feed.Folder };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        return Build(settings, _pipeName, events: null, new Mags.Install.Updater(feed.Locator, new Install.FakeFeedHost(), _log));
    }

    [Fact]
    public async Task RunAsync_TheGameStarts_ShowsItsChannelAndGoesOnAfterShutdown()
    {
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\PTU\Bin64\StarCitizen.exe", null);

        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(t => t.StartsWith("Mags: recording (PTU)\n", StringComparison.Ordinal)));

        await _app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.True(_tray.Closed);
        Assert.Contains("The app stopped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShutdownAsync_VoicesStepThrows_TheOthersRunAndTheRecorderWritesItsStop()
    {
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null);
        _reader.FailToStop = true;
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(t => t.StartsWith("Mags: recording (LIVE)\nVoice ready", StringComparison.Ordinal)));

        await _app.ShutdownAsync();
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        var log = _logText.ToString();
        Assert.Contains("The shutdown's step for push-to-talk failed: InvalidOperationException", log, StringComparison.Ordinal);
        // The collection counts, a later part's step, are logged at the start and at the shutdown's first step.
        Assert.Equal(2, Count(CollectionCounts.Prefix));
        Assert.Contains("\"kind\":\"app.stop\"", await File.ReadAllTextAsync(Path.Combine(_folder, Mags.Ledger.LedgerFile.FileName), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("The app stopped, with", log, StringComparison.Ordinal);
        Assert.True(_tray.Closed);
    }

    [Fact]
    public async Task LoadVoice_UsesThePlaybackDevicePickedBeforeTheStartAndMeanwhile()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true), PlaybackDevice = "{0.0.0.00000000}.{b}" });
        Assert.Null(_output.Device);
        var run = _app.RunAsync();
        await Eventually(() => _output.Device == "{0.0.0.00000000}.{b}");

        // A device chosen with the console command while the app runs takes effect at once.
        store.Update(settings => settings with { PlaybackDevice = "{0.0.0.00000000}.{c}" });
        await Eventually(() => _output.Device == "{0.0.0.00000000}.{c}");

        await _app.ShutdownAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ShutdownAsync_CalledTwice_StopsOnce()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Task.WhenAll(_app.ShutdownAsync(), _app.ShutdownAsync());
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(1, Count("The app stopped"));
    }

    [Fact]
    public async Task RunAsync_AShutdownBeganBefore_EndsWithoutStartingTheTrayOrTheDetection()
    {
        var shutdown = _app.ShutdownAsync();

        Assert.Equal(0, await _app.RunAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await shutdown.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(_tray.Started.IsCompleted);
        Assert.Equal(0, _process.Calls);
        Assert.Equal(1, Count("The app stopped"));
    }

    [Fact]
    public async Task Command_Quit_StopsTheApp()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.Quit();

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.True(_tray.Closed);
    }

    [Fact]
    public async Task Event_Show_StartsTheUiExecutable()
    {
        _keyboard.HasFocus = false;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(AppEvents.AskToShow(_showEvent));
        await Eventually(() => _commands.Count == 1);

        Assert.Equal(UiStarted, _commands[0]);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Event_ShowWhileTheGameHasTheFocus_StartsTheUiBehindIt()
    {
        _keyboard.HasFocus = true;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(AppEvents.AskToShow(_showEvent));
        await Eventually(() => _commands.Count == 1);

        Assert.Equal(UiStarted + " behind", _commands[0]);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_StartWithWindows_TogglesTheSettingTheKeyAndTheFile()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(Commands.StartsWithWindows);

        Commands.ToggleStartWithWindows();
        await Eventually(() => Commands.StartsWithWindows);

        Assert.Equal("\"C:\\App\\Mags.exe\"", _key.Value);
        Assert.Contains("\"startWithWindows\": true", await File.ReadAllTextAsync(Path.Combine(_folder, SettingsStore.FileName), TestContext.Current.CancellationToken), StringComparison.Ordinal);

        Commands.ToggleStartWithWindows();
        await Eventually(() => !Commands.StartsWithWindows);

        Assert.Null(_key.Value);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_StartWithWindows_TheRunKeyRefused_LeavesTheMarkAndTheSetting()
    {
        _key.RefuseWrites = true;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.ToggleStartWithWindows();
        await Eventually(() => _logText.ToString().Contains("Start with Windows was left as it was, since the Run key can't be changed", StringComparison.Ordinal));

        Assert.False(Commands.StartsWithWindows);
        Assert.Null(_key.Value);
        Assert.False(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().StartWithWindows);
        Assert.DoesNotContain("Mags.exe", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_StartWithWindows_TheSettingsCantBeWritten_PutsTheRunKeyBack()
    {
        // A folder where the file goes, so that the file can't replace it.
        File.Delete(Path.Combine(_folder, SettingsStore.FileName));
        Directory.CreateDirectory(Path.Combine(_folder, SettingsStore.FileName));
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.ToggleStartWithWindows();
        await Eventually(() => _logText.ToString().Contains("Start with Windows was left as it was, since the settings can't be written", StringComparison.Ordinal));

        Assert.False(Commands.StartsWithWindows);
        Assert.Null(_key.Value);
        Assert.DoesNotContain("Mags.exe", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_OpenDataFolder_OpensTheAppsFolder()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.OpenDataFolder();
        await Eventually(() => _opened.Count == 1);

        Assert.Equal(_folder, _opened[0]);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_Settings_StartsTheUiExecutable()
    {
        _keyboard.HasFocus = false;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.OpenSettings();
        await Eventually(() => _commands.Count == 1);

        Assert.Equal(UiStarted, _commands[0]);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_SettingsWhileTheGameHasTheFocus_StartsTheUiBehindItAndAsksTheUiThatConnects()
    {
        _keyboard.HasFocus = true;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.OpenSettings();
        await Eventually(() => _logText.ToString().Contains("The UI was started to open the settings window without the focus, since the game has it", StringComparison.Ordinal));

        Assert.Equal(UiStarted + " behind", Assert.Single(_commands));

        // A UI already running but not connected took no start with --no-activate, so it is asked as it connects, once.
        await using (var ui = await OpenUiAsync())
        {
            Assert.Equal(new AppMessage.ShowSettingsBehind(), await ReadAsync(ui));
        }

        await using var again = await OpenUiAsync();
        Commands.ToggleOverlay();
        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: null), await ReadUntilAsync<AppMessage.OverlayState>(again));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_SettingsWhileTheGameHasTheFocusAndAUiConnected_AsksItToOpenTheWindowBehind()
    {
        _keyboard.HasFocus = true;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.OpenSettings();

        Assert.Equal(new AppMessage.ShowSettingsBehind(), await ReadAsync(ui));
        await Eventually(() => _logText.ToString().Contains("The UI was asked to open the settings window without the focus, since the game has it", StringComparison.Ordinal));
        Assert.Empty(_commands);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_SettingsAUiConnected_StartsTheUiAsASecondStart()
    {
        _keyboard.HasFocus = false;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.OpenSettings();
        await Eventually(() => _commands.Count == 1);

        Assert.Equal(UiStarted, _commands[0]);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_SetupNotSeen_OpensTheWindowForTheFirstStart()
    {
        _keyboard.HasFocus = false;
        var unseen = new Settings { StartWithWindows = false };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(unseen);
        using var app = Build(unseen, _pipeName, events: null);
        var run = app.RunAsync();

        await Eventually(() => _commands.Contains(UiStarted));
        Assert.Contains("The settings window was opened for the first start", _logText.ToString(), StringComparison.Ordinal);

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_SetupNotSeenAndTheGameHasTheFocus_OpensTheWindowBehindIt()
    {
        _keyboard.HasFocus = true;
        var unseen = new Settings { StartWithWindows = false };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(unseen);
        using var app = Build(unseen, _pipeName, events: null);
        var run = app.RunAsync();

        await Eventually(() => _logText.ToString().Contains("The settings window was opened for the first start, without the focus, since the game has it", StringComparison.Ordinal));
        Assert.Contains(UiStarted + " behind", _commands);

        // A UI already running but not connected took no start with --no-activate, so it is asked as it connects.
        await using var ui = await ConnectUiAsync();
        Assert.Equal(new AppMessage.ShowSettingsBehind(), await ReadUntilAsync<AppMessage.ShowSettingsBehind>(ui));

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_SetupSeen_OpensNoWindow()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The first start's check is posted before a UI's connection is handled, so it has run once a UI is open.
        await using var ui = await OpenUiAsync();

        Assert.Empty(_commands);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_AUiConnects_IsSentTheSetupsState()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();
        var state = await ReadUntilAsync<AppMessage.SetupState>(ui);

        Assert.True(state.Seen);
        Assert.False(state.VoiceFiles);
        Assert.False(state.PushToTalk);
        Assert.True(state.AnthropicKey);
        Assert.False(state.Overlay);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetupSeen_WritesItAndSendsTheNewState()
    {
        _keyboard.HasFocus = false;
        var unseen = new Settings { StartWithWindows = false };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(unseen);
        using var app = Build(unseen, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetupSeen(), TestContext.Current.CancellationToken);

        Assert.True(Assert.IsType<AppMessage.SetupState>(await ReadAsync(ui)).Seen);
        Assert.True(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().SetupSeen);
        Assert.Contains("The first start's settings window was seen", _logText.ToString(), StringComparison.Ordinal);

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task OpenSettingsAt_AUiConnected_SendsItThePage()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        _app.OpenSettingsAt(new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.ChatMuteKey));

        Assert.Equal(new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.ChatMuteKey), await ReadAsync(ui));
        Assert.Empty(_commands);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task OpenSettingsAt_NoUiConnected_StartsTheUiAtThePageAndSendsItAsItConnects()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        _app.OpenSettingsAt(new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.ChatMuteKey));

        await Eventually(() => _commands.Contains(UiStarted + " at keyBindings#chatMuteKey"));

        // A UI already running took the start as a second start, so the page is sent as a UI connects, once.
        await using (var ui = await OpenUiAsync())
        {
            Assert.Equal(new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.ChatMuteKey), await ReadAsync(ui));
        }

        await using var again = await OpenUiAsync();
        Commands.ToggleOverlay();
        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: null), await ReadUntilAsync<AppMessage.OverlayState>(again));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_Report_WithNoUi_StartsTheUiWithTheReport_AndAsksTheUiThatConnects()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.OpenReport();
        await Eventually(() => _commands.Count == 1);

        Assert.Equal(UiStarted + " with the report", _commands[0]);

        // A UI that connects then is asked for the report, in case it was one already running that opened its settings.
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.ShowReport>(ui);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_Report_WithAUiConnected_SendsShowReport_AndAnAskIsAnsweredWithTheOverlayOff()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();
        Assert.False((await ReadUntilAsync<AppMessage.OverlayState>(ui)).On);

        Commands.OpenReport();
        Assert.False((await ReadUntilAsync<AppMessage.ShowReport>(ui)).Unplaced);

        // A period not well formed is refused; the next answer is the one for all time.
        await ui.WriteAsync(new UiMessage.AskReport("MARKER-PERIOD"), TestContext.Current.CancellationToken);
        await ui.WriteAsync(new UiMessage.AskReport(ReportPeriod.AllTime), TestContext.Current.CancellationToken);
        Assert.Empty((await ReadUntilAsync<AppMessage.ReportPeriods>(ui)).Months);
        var pages = new List<ReportPageName>();
        for (var i = 0; i < 4; i++)
        {
            var page = await ReadUntilAsync<AppMessage.ReportPage>(ui);
            Assert.Equal(ReportPeriod.AllTime, page.Period);
            pages.Add(page.Page);
        }

        Assert.Equal([ReportPageName.Earnings, ReportPageName.RunningCosts, ReportPageName.Losses, ReportPageName.Fuel], pages);
        Assert.Empty(_commands);

        await _app.ShutdownAsync();
        await run;
        var log = _logText.ToString();
        Assert.Contains("A report was asked for a period that is not one", log, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_LabelEntries_WithNoUi_StartsTheUiAtTheUnplacedEntries_AndAsksTheUiThatConnects()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Commands.OpenLabelling();
        await Eventually(() => _commands.Count == 1);

        Assert.Equal(UiStarted + " with the unplaced entries", _commands[0]);
        await using var ui = await ConnectUiAsync();
        Assert.True((await ReadUntilAsync<AppMessage.ShowReport>(ui)).Unplaced);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Command_LabelEntries_WithAUiConnected_SendsShowReport_AndListUnplacedIsAnswered()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        Commands.OpenLabelling();
        Assert.True((await ReadUntilAsync<AppMessage.ShowReport>(ui)).Unplaced);
        await ui.WriteAsync(new UiMessage.ListUnplaced(), TestContext.Current.CancellationToken);
        var list = await ReadUntilAsync<AppMessage.UnplacedEntries>(ui);

        Assert.Equal(1, list.Listing);
        Assert.Empty(_commands);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Start_NoButtonPicked_SaysWhyAndOffersTryAgain_AndAButtonPickedLoadsVoice()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice: no push-to-talk button is picked\nGame data: not built yet", StringComparison.Ordinal));

        Assert.False(_app.VoiceReady);
        Assert.True(Commands.OffersVoiceAgain);
        Assert.False(_reader.Reading);

        // A button the console command picked while the app runs, which the change of the settings reads.
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Update(settings => settings with { SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        await Eventually(() => _app.VoiceReady);

        // The test's folder holds no clips, so the speaker's note still offers to try voice again.
        Assert.True(Commands.OffersVoiceAgain);
        Assert.True(_reader.Reading);
        Assert.NotNull(_reader.Buttons?.Shared);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Start_AButtonPicked_LoadsVoiceWithNoSwitch()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The test's folder holds no clips, so a system sound stands in for them.
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice ready, clips missing\nGame data: not built yet", StringComparison.Ordinal));
        Assert.True(_app.VoiceReady);
        Assert.True(Commands.OffersVoiceAgain);
        Assert.True(_reader.Reading);
        Assert.Equal(1, _speech.Loads);

        // A change of a setting that is not voice's leaves voice loaded as it is.
        Commands.ToggleCallouts();
        await Eventually(() => !Commands.CalloutsOn);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(1, _speech.Loads);

        await _app.ShutdownAsync();
        await run;
        Assert.False(_reader.Reading);
    }

    [Fact]
    public async Task Start_TheModelFails_SaysWhy_AndTryAgainLoadsItOnceFixed()
    {
        _speech.Problem = new Mags.Voice.SpeechModelMissing();
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice: the speech model is not in the app's folder\nGame data: not built yet", StringComparison.Ordinal));

        Assert.True(Commands.OffersVoiceAgain);
        Assert.False(_reader.Reading);

        // The player places the model, as setup does, and picks "Try voice again".
        _speech.Problem = null;
        Commands.TryVoiceAgain();
        await Eventually(() => _app.VoiceReady);

        // Push-to-talk is ready; the clips' note alone still offers it.
        Assert.True(Commands.OffersVoiceAgain);
        Assert.True(_reader.Reading);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task TryVoiceAgain_ASpeakersNoteShows_IsOfferedAndChecksTheSpeakerAgain()
    {
        _speech.Problem = null;
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log)
            .Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        _voiceLoader.Present = false;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _app.VoiceReady);

        // Push-to-talk is ready, but the speaker notes its voice missing.
        Assert.True(Commands.OffersVoiceAgain);

        _voiceLoader.Present = true;
        Commands.TryVoiceAgain();
        await Eventually(() => _voiceLoader.Loads == 1);

        Assert.Contains("Checked the clips again", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheDownloadsEnd_TriesVoiceAgain()
    {
        _voiceLoader.Present = false;
        using var app = Build(new Settings { StartWithWindows = false, SetupSeen = true }, _pipeName, events: null, downloads: new NoHost());
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The speaking voice's files are missing", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.OfferDownloads(), TestContext.Current.CancellationToken);
        var offer = await ReadUntilAsync<AppMessage.DownloadOffer>(ui);
        _voiceLoader.Present = true;
        await ui.WriteAsync(new UiMessage.StartDownloads(offer.OfferId), TestContext.Current.CancellationToken);

        Assert.Equal(ActionOutcome.Failed, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);
        await Eventually(() => _logText.ToString().Contains("Checked the clips again", StringComparison.Ordinal));
        await Eventually(() => _voiceLoader.Loads == 1);

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_PickButton_APressIsKeptNamedAndReadOnceThePickEnds()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _reader.Reading);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Private), TestContext.Current.CancellationToken);
        Assert.Equal(ActionKind.PickButton, (await ReadUntilAsync<AppMessage.ActionStarted>(ui)).Kind);
        await Eventually(() => _picker.Waiting);

        // Raw Input is registered once per process, so push-to-talk reads nothing while the pick does.
        Assert.False(_reader.Reading);
        Assert.Equal(TimeSpan.FromSeconds(10), _picker.Waited);
        Assert.False(Commands.OffersVoiceAgain);

        // A second pick is refused, and leaves the first holding the buttons.
        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Shared), TestContext.Current.CancellationToken);
        Assert.Equal(ActionRefusal.AnotherRuns, (await ReadUntilAsync<AppMessage.ActionRefused>(ui)).Reason);
        Assert.False(Commands.OffersVoiceAgain);
        Assert.True(_picker.Press(PushToTalkButton.Key(0x3E, extended: false), "F4 by name"));

        var heard = await ReadUntilAsync<AppMessage.ButtonHeard>(ui);
        Assert.Equal((ButtonMode.Private, "F4 by name", (ButtonRefusal?)null), (heard.Mode, heard.Name, heard.Refusal));
        Assert.NotNull(heard.BoundTo);
        var settings = await ReadUntilAsync<AppMessage.SettingsState>(ui);
        Assert.Equal(("key 3E", "key 1D"), (settings.PrivateButton, settings.SharedButton));
        Assert.Equal(ActionOutcome.Done, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);

        Assert.Equal(PushToTalkButton.Key(0x3E, extended: false), store.Load().PrivateButton);
        await Eventually(() => _reader.Reading && _reader.Buttons?.Private is not null);
        Assert.DoesNotContain("F4 by name", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("The private push-to-talk button was picked, a key bound in the game", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetMuteKey_KeepsAFreeKeyAndRefusesABoundOne()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetMuteKey("f16"), TestContext.Current.CancellationToken);
        Assert.Equal("f16", (await ReadUntilAsync<AppMessage.MuteKeys>(ui)).Current);
        Assert.Equal("f16", store.Load().MuteKey);

        // A key no keyboard has can't be bound by the defaults, so a push-to-talk button stands in for an unusable one.
        var f17 = GameKeys.Of("f17")!.Value;
        store.Update(settings => settings with { SharedButton = PushToTalkButton.Key(f17.Code, f17.IsExtended) });
        await Eventually(() => _reader.Reading);
        await ui.WriteAsync(new UiMessage.SetMuteKey("f17"), TestContext.Current.CancellationToken);
        var keys = await ReadUntilAsync<AppMessage.MuteKeys>(ui);
        Assert.Equal("f16", keys.Current);
        Assert.Equal(MuteKeyRefusal.PushToTalkButton, keys.Keys.Single(k => k.Key == "f17").Refusal);
        Assert.Equal("f16", store.Load().MuteKey);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_ListPhrases_TheGameNotRunning_AnswersWithTheDefaultsList()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.ListPhrases(), TestContext.Current.CancellationToken);
        var phrases = await ReadUntilAsync<AppMessage.Phrases>(ui);

        Assert.False(phrases.PlayersBindings);
        Assert.Equal(PhraseTable.Commands.Count, phrases.Total);
        Assert.Contains(phrases.Unbound, phrase => phrase.Phrase == "deploy landing gear");

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_ListNotesAndEraseAll_AnswerWithTheNotes()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.ListNotes(), TestContext.Current.CancellationToken);
        var listed = await ReadUntilAsync<AppMessage.MagsNotes>(ui);
        await ui.WriteAsync(new UiMessage.EraseAllNotes(), TestContext.Current.CancellationToken);
        var erased = await ReadUntilAsync<AppMessage.MagsNotes>(ui);

        Assert.Empty(listed.Kept);
        Assert.Null(listed.Erasure);
        Assert.Empty(erased.Kept);
        Assert.Equal(NoteErasure.Erased, erased.Erasure);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_PickButton_TheFirstButton_StartsPushToTalk()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("no push-to-talk button is picked", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Shared), TestContext.Current.CancellationToken);
        await Eventually(() => _picker.Waiting);
        Assert.True(_picker.Press(PushToTalkButton.Key(0x65, extended: false), "F14"));

        var heard = await ReadUntilAsync<AppMessage.ButtonHeard>(ui);
        Assert.Null(heard.BoundTo);
        Assert.Equal(ActionOutcome.Done, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);
        await Eventually(() => _reader.Reading && _reader.Buttons?.Shared is not null);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_PickButton_NothingPressedInTime_KeepsNothingAndReadsAgain()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _reader.Reading);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Private), TestContext.Current.CancellationToken);
        await Eventually(() => _picker.Waiting);
        _picker.TimeOut();

        Assert.Equal(ActionOutcome.NothingPressed, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);
        Assert.Null(store.Load().PrivateButton);
        await Eventually(() => _reader.Reading);
        Assert.Equal(2, _reader.Starts);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_PickButton_TheOtherModesButton_IsRefusedWithItsName()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _reader.Reading);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Private), TestContext.Current.CancellationToken);
        await Eventually(() => _picker.Waiting);
        Assert.True(_picker.Press(PushToTalkButton.Key(0x1D, extended: true), "Right Ctrl"));

        Assert.Equal(new AppMessage.ButtonHeard(ButtonMode.Private, "Right Ctrl", ButtonRefusal.OtherModesButton, null), await ReadUntilAsync<AppMessage.ButtonHeard>(ui));
        Assert.Equal(ActionOutcome.Refused, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);
        Assert.Null(store.Load().PrivateButton);
        await Eventually(() => _reader.Reading);
        Assert.DoesNotContain("Right Ctrl", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_PickButton_Cancelled_KeepsNothingAndReadsAgain()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _reader.Reading);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Private), TestContext.Current.CancellationToken);
        var started = await ReadUntilAsync<AppMessage.ActionStarted>(ui);
        await Eventually(() => _picker.Waiting);
        await ui.WriteAsync(new UiMessage.CancelAction(started.Id), TestContext.Current.CancellationToken);

        Assert.Equal(ActionOutcome.Cancelled, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);
        Assert.False(_picker.Press(PushToTalkButton.Key(0x65, extended: false), "F14"));
        Assert.Null(store.Load().PrivateButton);
        await Eventually(() => _reader.Reading);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_PickButton_TheWindowNotInFront_IsRefusedOrTakesNoPress()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        _inFront = false;
        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Private), TestContext.Current.CancellationToken);
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.WindowNotInFront), await ReadUntilAsync<AppMessage.ActionRefused>(ui));
        Assert.False(_picker.Waiting);

        // A pick started in front takes no press once another window is.
        _inFront = true;
        await ui.WriteAsync(new UiMessage.PickButton(ButtonMode.Private), TestContext.Current.CancellationToken);
        await Eventually(() => _picker.Waiting);
        _inFront = false;
        Assert.False(_picker.Press(PushToTalkButton.Key(0x65, extended: false), "F14"));
        _picker.TimeOut();
        Assert.Equal(ActionOutcome.NothingPressed, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_ClearButton_ForgetsItAndSendsTheSettings()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _reader.Reading);
        await using var ui = await ConnectUiAsync();
        Assert.Equal("key 1D", (await ReadUntilAsync<AppMessage.SettingsState>(ui)).SharedButton);

        await ui.WriteAsync(new UiMessage.ClearButton(ButtonMode.Shared), TestContext.Current.CancellationToken);

        Assert.Null((await ReadUntilAsync<AppMessage.SettingsState>(ui)).SharedButton);
        Assert.Null(store.Load().SharedButton);
        await Eventually(() => !_reader.Reading);
        Assert.Contains("The shared push-to-talk button was cleared", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Start_NoStoreOfPlaces_NotesItOnItsOwnLineAndOffersTheUpdate_WhateverVoicesState()
    {
        // No button picked, so that push-to-talk is not ready: the store is wanted all the same.
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice: no push-to-talk button is picked\nGame data: not built yet", StringComparison.Ordinal));

        Assert.True(Commands.PlacesNeedUpdate);

        // A file written while the app runs, as by the update, takes the note away.
        UniverseFile.Write(
            UniverseFile.PathFor(_folder, "LIVE"),
            Mags.Tests.Places.TestPlaces.Store());
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice: no push-to-talk button is picked", StringComparison.Ordinal));
        Assert.False(Commands.PlacesNeedUpdate);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Voice_NoKey_LoadsWithAnswersOff()
    {
        _keys.Keys.Clear();
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice ready, answers off: no Anthropic key, clips missing\nGame data: not built yet", StringComparison.Ordinal));

        Assert.True(_app.VoiceReady);
        Assert.Contains("Answers are off, since no Anthropic key is set", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Voice_AUniversesFile_GivesTheSpeechModelThePromptBuiltFromIt()
    {
        UniverseFile.Write(UniverseFile.PathFor(_folder, "LIVE"), Mags.Tests.Places.TestPlaces.Store());
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _app.VoiceReady);

        Assert.EndsWith(", Kesh Gateway.", _speech.Speech.Prompt, StringComparison.Ordinal);
        Assert.StartsWith(PhraseTable.Prompt[..^1], _speech.Speech.Prompt, StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Voice_NoSpeakingVoice_LoadsWithTheNote()
    {
        _voiceLoader.Present = false;
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice ready, clips missing, no speaking voice\nGame data: not built yet", StringComparison.Ordinal));

        Assert.True(_app.VoiceReady);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Voice_WithAKey_LogsNoPartOfIt()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _app.VoiceReady);
        await _app.ShutdownAsync();
        await run;

        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-ant", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PrivatePress_TheMuteKeyRefused_PlaysCantMuteAtTheRelease()
    {
        _keyboard.Refuse = true;
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, PrivateButton = PushToTalkButton.Key(0x1D, extended: true) });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _app.VoiceReady);

        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        await Eventually(() => _logText.ToString().Contains("A private press opened no microphone, since the mute key was refused", StringComparison.Ordinal));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("the clip cant_mute", _logText.ToString(), StringComparison.Ordinal);

        // The test's folder holds no clips, so a system sound stands in for it.
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Released);
        await Eventually(() => _logText.ToString().Contains("A system sound stood in for the clip cant_mute", StringComparison.Ordinal));

        await _app.ShutdownAsync();
        await run;
    }

    [Theory]
    [InlineData("SwitchOnTelemetry", "gameTelemetry")]
    [InlineData("SetUpVoice", "voiceFiles")]
    [InlineData("PickButtons", "keyBindings#pushToTalk")]
    [InlineData("UpdatePlaces", "gameData")]
    public async Task MenuItem_ASetupItem_OpensItsPageAndNoTerminal(string item, string page)
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        TrayWindow.Choose(Enum.Parse<TrayWindow.MenuItem>(item), Commands);
        await Eventually(() => _commands.Count == 1);

        Assert.Equal($"{UiStarted} at {page}", _commands[0]);

        await _app.ShutdownAsync();
        await run;
    }

    [Theory]
    [InlineData("Report")]
    [InlineData("LabelEntries")]
    [InlineData("Settings")]
    [InlineData("Overlay")]
    public void MenuItem_NotASetupItem_OpensNoPage(string item) =>
        Assert.Null(TrayWindow.PageOf(Enum.Parse<TrayWindow.MenuItem>(item)));

    [Fact]
    public async Task RunAsync_TheTrayFails_ExitsWith1AndStops()
    {
        _tray.FailToRun = true;

        var exitCode = await _app.RunAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("The tray icon failed", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("The app stopped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pipe_TheUiConnects_SendsTheSettingsTheStateAndTheOverlay()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await using var ui = await ConnectUiAsync();

        Assert.Equal(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await ReadAsync(ui));
        Assert.Equal("f13", Assert.IsType<AppMessage.MuteKeys>(await ReadAsync(ui)).Current);
        Assert.Null(Assert.IsType<AppMessage.OverlayHotkeyState>(await ReadAsync(ui)).Current);

        // Telemetry's check, as the settings are sent, sends the setup's state, so that it is not sent again after.
        Assert.IsType<AppMessage.SetupState>(await ReadAsync(ui));
        var devices = Assert.IsType<AppMessage.PlaybackDevices>(await ReadAsync(ui));
        Assert.Equal([new DeviceOption("{speakers}", "Speakers", IsDefault: true), new DeviceOption("{mixer}", "Mixer input", IsDefault: false)], devices.Devices);
        Assert.Null(devices.Picked);
        var microphones = Assert.IsType<AppMessage.Microphones>(await ReadAsync(ui));
        Assert.Equal([new DeviceOption("{headset}", "Headset", IsDefault: true), new DeviceOption("{desk}", "Desk microphone", IsDefault: false)], microphones.Devices);
        Assert.Null(microphones.Picked);
        Assert.Equal(new AppMessage.AppState(new AppActivity.Waiting()), await ReadAsync(ui));
        Assert.IsType<AppMessage.GameDataState>(await ReadAsync(ui));
        Assert.Equal(new AppMessage.OverlayState(On: false, ProcessId: null), await ReadAsync(ui));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheUiConnects_SendsTheTelemetrysStateAndVoicesForTheStatusPage()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await using var ui = await ConnectUiAsync();
        var telemetry = await ReadUntilAsync<AppMessage.TelemetryState>(ui);
        var voice = await ReadUntilAsync<AppMessage.VoiceState>(ui);

        // No game runs, so the service has not answered and the build's offer is not known, whatever the PC's user.cfg says.
        Assert.NotEqual(TelemetryService.Answering, telemetry.Service);
        Assert.True(telemetry.Offer is BuildOffer.NotKnown or BuildOffer.CommandsOff);
        Assert.NotNull(voice.Condition);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TryVoiceAgain_Offered_LoadsVoiceAgain()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();

        // No button is picked, so push-to-talk fails and the tray offers to try again.
        await Eventually(() => Commands.OffersVoiceAgain);
        const string NotStarted = "Push-to-talk did not start, since no push-to-talk button is picked";
        var loaded = Count(NotStarted);
        await ui.WriteAsync(new UiMessage.TryVoiceAgain(), TestContext.Current.CancellationToken);

        await Eventually(() => Count(NotStarted) > loaded);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task ToggleOverlay_WithTheUiConnected_WritesTheSwitchAndSendsIt()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.ToggleOverlay();

        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: null), await ReadUntilAsync<AppMessage.OverlayState>(ui));
        Assert.True((await ReadUntilAsync<AppMessage.SettingsState>(ui)).Overlay);
        Assert.True(Commands.OverlayOn);
        Assert.True(store.Load().Overlay);

        // No game runs, so no UI is started for the overlay.
        Assert.DoesNotContain(UiStartedForOverlay, _commands);

        Commands.ToggleOverlay();

        Assert.Equal(new AppMessage.OverlayState(On: false, ProcessId: null), await ReadUntilAsync<AppMessage.OverlayState>(ui));
        Assert.False((await ReadUntilAsync<AppMessage.SettingsState>(ui)).Overlay);
        Assert.False(store.Load().Overlay);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetOverlay_WritesItAndSendsWhatWasWritten()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetOverlay(On: true), TestContext.Current.CancellationToken);

        Assert.True((await ReadUntilAsync<AppMessage.SettingsState>(ui)).Overlay);
        Assert.True(Commands.OverlayOn);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetOverlayHotkey_SwitchOff_KeepsItUnregisteredUntilTheSwitchIsOn()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        var hotkey = new Hotkey("o", Ctrl: false, Alt: true, Shift: false, Win: false);
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetOverlayHotkey(hotkey), TestContext.Current.CancellationToken);

        // Checked by registering it, kept, and let go at once while the overlay is off.
        Assert.Equal(hotkey, (await ReadUntilAsync<AppMessage.OverlayHotkeyState>(ui)).Current);
        Assert.Equal(hotkey, store.Load().OverlayHotkey);
        Assert.Null(_tray.Held);
        Assert.True((await ReadUntilAsync<AppMessage.SetupState>(ui)).Overlay);

        Commands.ToggleOverlay();
        await Eventually(() => _tray.Held == hotkey);

        Commands.ToggleOverlay();
        await Eventually(() => _tray.Held is null);
        Assert.Equal(hotkey, store.Load().OverlayHotkey);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task OverlayHotkeyPressed_SwitchOnAndTheGameRuns_PassesTheFrontAndSendsThePress()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();
        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: null), await ReadUntilAsync<AppMessage.OverlayState>(ui));

        // No game runs: a press is not passed on, nor the foreground, so the next message the UI reads is the game's start.
        Commands.OverlayHotkeyPressed();
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null, 4242);
        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: 4242), await ReadUntilAsync<AppMessage.OverlayState>(ui));
        lock (_launcher.FrontPassed)
        {
            Assert.Empty(_launcher.FrontPassed);
        }

        // An outcome no press asked for is dropped without a line, so that a client can't fill the log; the conversation
        // asked for after it shows it was taken.
        await ui.WriteAsync(new UiMessage.HotkeyOutcome(ModeOutcome.Opened), TestContext.Current.CancellationToken);
        await ui.WriteAsync(new UiMessage.ListConversation(), TestContext.Current.CancellationToken);
        await ReadUntilAsync<AppMessage.Conversation>(ui);

        // The foreground is asked for the pipe's client, this test's process, which the launcher checks it started.
        Commands.OverlayHotkeyPressed();
        await ReadUntilAsync<AppMessage.OverlayHotkeyPressed>(ui);
        lock (_launcher.FrontPassed)
        {
            Assert.Equal([Environment.ProcessId], _launcher.FrontPassed);
        }

        // Each step is logged: the press dropped, the foreground not passed and why, and what the UI says it did.
        await ui.WriteAsync(new UiMessage.HotkeyOutcome(ModeOutcome.FrontNotTaken), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("did not give the overlay the front", StringComparison.Ordinal));
        await app.ShutdownAsync();
        await run;

        var log = _logText.ToString();
        Assert.Contains("The overlay's hotkey was pressed, and the press was dropped, since the game is not seen running", log, StringComparison.Ordinal);
        Assert.Contains("The overlay's hotkey was pressed, and the UI was not passed the foreground, since Windows refused it with error 5", log, StringComparison.Ordinal);
        Assert.Contains("The overlay's interactive mode closed again at once, since Windows did not give the overlay the front", log, StringComparison.Ordinal);
        Assert.DoesNotContain("The overlay's interactive mode opened", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Press_OverlayOn_SendsTheStagesAndTheLines_AndLogsNoWordOfThem()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => app.VoiceReady);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        // Marker words no phrase matches go to the LLM, whose request fails, so the player hears "No answer came.".
        // The clip is held with the model until the release's stage is read, as a real one takes a moment.
        using var released = new ManualResetEventSlim();
        _speech.Speech.Transcribing = () => released.Wait(TimeSpan.FromSeconds(10));
        _speech.Speech.Texts.Enqueue(" [wind] MARKER-HEARD   about MARKER-PLACE.");
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        _microphone.Deliver(8000);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Released);

        var sent = await ReadVoiceAsync(ui, 2);
        released.Set();
        sent.AddRange(await ReadVoiceAsync(ui, 3));
        Assert.Equal(new VoicePanelStage.Listening(ButtonMode.Shared, ChatMuted.Open), Assert.IsType<AppMessage.VoiceStage>(sent[0]).Stage);
        Assert.IsType<VoicePanelStage.Idle>(Assert.IsType<AppMessage.VoiceStage>(sent[1]).Stage);
        var heard = Assert.IsType<AppMessage.ConversationLine>(sent[2]);
        Assert.Equal((ConversationKind.Heard, "MARKER-HEARD about MARKER-PLACE."), (heard.Kind, heard.Text));
        Assert.IsType<VoicePanelStage.WaitingForAnswer>(Assert.IsType<AppMessage.VoiceStage>(sent[3]).Stage);

        // The exchange's end and its clip's start come from two threads, so either may come first, the fifth message read
        // above among them: the end's stage or the clip's line. The panel is idle once both have come and the clip ended.
        var rest = sent[4..];
        while (!rest.OfType<AppMessage.ConversationLine>().Any() || rest[^1] is not AppMessage.VoiceStage { Stage: VoicePanelStage.Idle })
        {
            rest.AddRange(await ReadVoiceAsync(ui, 1));
        }

        var clip = Assert.Single(rest.OfType<AppMessage.ConversationLine>());
        Assert.Equal((ConversationKind.Clip, "No answer came.", heard.Id + 1), (clip.Kind, clip.Text, clip.Id));
        Assert.All(rest.OfType<AppMessage.VoiceStage>(), stage => Assert.True(stage.Stage is VoicePanelStage.Idle or VoicePanelStage.Speaking, $"{stage.Stage}"));

        await app.ShutdownAsync();
        await run;
        AssertNoMarkerInTheLogOrAFile();
    }

    [Fact]
    public async Task AskTyped_MarkersInTheQuestionAndTheAnswer_ReachThePanelsAndNoLogNorFile()
    {
        // DATA-29: the typed question goes from the conversation panel's field over the pipe, the answer comes back
        // as a line and in the history, both panels show them, and neither the log nor a file the app wrote holds a
        // marker. The UI process keeps no log and writes no file of its own.
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        _llm.Answer("MARKER-ANSWER made twelve.");
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => app.VoiceReady);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        var conversation = new global::MagsUI.Overlay.ConversationPanelModel();
        var voice = new global::MagsUI.Overlay.VoicePanelModel(new TimerTime(), work => work());
        string? asked = null;
        conversation.AskRequested += question => asked = question;
        conversation.Field = "what did MARKER-TYPED make";
        Assert.True(conversation.Send());
        await ui.WriteAsync(new UiMessage.AskTyped(Assert.IsType<string>(asked)), TestContext.Current.CancellationToken);

        var typed = await ReadUntilAsync<AppMessage.ConversationLine>(ui);
        var answer = await ReadUntilAsync<AppMessage.ConversationLine>(ui);
        Assert.Equal((ConversationKind.Answer, "MARKER-ANSWER made twelve."), (answer.Kind, answer.Text));
        foreach (var line in new[] { typed, answer })
        {
            conversation.Add(line);
            voice.Add(line);
        }

        await ui.WriteAsync(new UiMessage.ListConversation(), TestContext.Current.CancellationToken);
        conversation.Show(await ReadUntilAsync<AppMessage.Conversation>(ui));
        string[] shown = ["“what did MARKER-TYPED make”", "MARKER-ANSWER made twelve."];
        Assert.Equal(shown, conversation.Lines.Select(line => line.Text));
        Assert.Equal(shown, voice.Lines.Select(line => line.Text));

        await app.ShutdownAsync();
        await run;
        AssertNoMarkerInTheLogOrAFile();
    }

    [Fact]
    public async Task AskTyped_OverlayOn_ShowsTheQuestionAndItsEnd_HoldsThemInTheHistory_AndLogsNoWordOfThem()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => app.VoiceReady);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        // A question past 500 characters, and an empty one, are refused, and so add no line: the next line is the one
        // that follows them. One within the bound once trimmed is taken, trimmed.
        await ui.WriteAsync(new UiMessage.AskTyped(new string('a', UiMessage.LongestTypedQuestion + 1)), TestContext.Current.CancellationToken);
        await ui.WriteAsync(new UiMessage.AskTyped("   "), TestContext.Current.CancellationToken);
        await ui.WriteAsync(new UiMessage.AskTyped("  what did MARKER-TYPED make" + new string(' ', UiMessage.LongestTypedQuestion)), TestContext.Current.CancellationToken);

        var typed = await ReadUntilAsync<AppMessage.ConversationLine>(ui);
        Assert.Equal((ConversationKind.Typed, "what did MARKER-TYPED make"), (typed.Kind, typed.Text));

        // The request fails here, so the speaker says the clip, and its words are a line, as for a spoken question.
        var ended = await ReadUntilAsync<AppMessage.ConversationLine>(ui);
        Assert.Equal((ConversationKind.Clip, typed.Id + 1), (ended.Kind, ended.Id));

        await ui.WriteAsync(new UiMessage.ListConversation(), TestContext.Current.CancellationToken);
        var history = await ReadUntilAsync<AppMessage.Conversation>(ui);
        Assert.Equal([typed, ended], history.Lines);

        await app.ShutdownAsync();
        await run;
        var log = _logText.ToString();
        Assert.Contains("A typed question was refused, since it is longer than 500 characters", log, StringComparison.Ordinal);
        Assert.Contains("A typed question was refused, since it is empty", log, StringComparison.Ordinal);
        AssertNoMarkerInTheLogOrAFile();
    }

    /// <summary>
    /// DATA-29: no marker in the app's log, nor in any file under the app's folder, the ledger and the settings among
    /// them, so that what was said, typed or answered is kept in memory alone (DATA-19). The list of words spelled out
    /// is DATA-19's exception: a marker word may be in it, alone with its count, never with a word beside it.
    /// </summary>
    private void AssertNoMarkerInTheLogOrAFile()
    {
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (Path.GetFileName(file) is Mags.Voice.Speaking.SpelledWords.FileName or $"{Mags.Voice.Speaking.SpelledWords.FileName}.tmp")
            {
                Assert.All(text.Split('\n', StringSplitOptions.RemoveEmptyEntries), line => Assert.Matches(@"^[^\s]+\t\d+$", line));
                continue;
            }

            Assert.False(text.Contains("MARKER", StringComparison.OrdinalIgnoreCase), $"A marker is in {Path.GetFileName(file)}.");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AskTyped_Answered_SpokenOrInTheSilentMode_ItsSentenceIsALineOfTheHistory(bool silent)
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true, SilentMode = silent, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        _llm.Answer("Mining made twelve.");
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => app.VoiceReady);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        await ui.WriteAsync(new UiMessage.AskTyped("what did mining make"), TestContext.Current.CancellationToken);

        var typed = await ReadUntilAsync<AppMessage.ConversationLine>(ui);
        Assert.Equal(ConversationKind.Typed, typed.Kind);
        var answer = await ReadUntilAsync<AppMessage.ConversationLine>(ui);
        Assert.Equal((ConversationKind.Answer, "Mining made twelve."), (answer.Kind, answer.Text));

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task SetPanel_AValidEntry_IsWrittenAndSentBack_AndOneOffTheMonitorIsNot()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true };
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();

        // A UI that connects is sent the entries held, none until the player changes a panel.
        Assert.Empty((await ReadUntilAsync<AppMessage.PanelsState>(ui)).Entries);

        await ui.WriteAsync(new UiMessage.SetPanel(PanelName.Voice, Shown: false, PanelCorner.BottomLeft, 0.1, 0.2), TestContext.Current.CancellationToken);
        var voice = new PanelEntry(PanelName.Voice, Shown: false, PanelCorner.BottomLeft, 0.1, 0.2);
        Assert.Equal([voice], (await ReadUntilAsync<AppMessage.PanelsState>(ui)).Entries);

        await ui.WriteAsync(new UiMessage.SetPanel(PanelName.Status, Shown: true, PanelCorner.TopLeft, 1.5, 0), TestContext.Current.CancellationToken);
        Assert.Equal([voice], (await ReadUntilAsync<AppMessage.PanelsState>(ui)).Entries);

        await app.ShutdownAsync();
        await run;
        Assert.Equal([voice], store.Read()!.OverlayPanels);
        Assert.Contains("A panel's place was not kept, since it names no panel or corner, or a share outside 0 to 1", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListConversation_OverlayOff_IsAnsweredWithNone()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        await ui.WriteAsync(new UiMessage.AskTyped("what did I make"), TestContext.Current.CancellationToken);
        await ui.WriteAsync(new UiMessage.ListConversation(), TestContext.Current.CancellationToken);

        Assert.Empty((await ReadUntilAsync<AppMessage.Conversation>(ui)).Lines);

        await app.ShutdownAsync();
        await run;
        Assert.Contains("A typed question was refused, since the overlay is off", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UiConnects_DuringAPress_IsSentTheListeningStage()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => app.VoiceReady);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        await Eventually(() => _logText.ToString().Contains("A shared press", StringComparison.Ordinal));
        await using var ui = await ConnectUiAsync();

        Assert.Equal(new VoicePanelStage.Listening(ButtonMode.Shared, ChatMuted.Open), Assert.IsType<AppMessage.VoiceStage>(Assert.Single(await ReadVoiceAsync(ui, 1))).Stage);

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Press_OverlayOff_SendsNoStageAndNoLine()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => app.VoiceReady);
        await using var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);

        _speech.Speech.Texts.Enqueue("what is the weather");
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        _microphone.Deliver(8000);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Released);
        await Eventually(() => _logText.ToString().Contains("the clip no_answer", StringComparison.Ordinal));

        // The switch's state is the next message the overlay could take, so none came before it.
        await ui.WriteAsync(new UiMessage.SetOverlay(true), TestContext.Current.CancellationToken);
        AppMessage? next;
        do
        {
            next = await ReadAsync(ui);
            Assert.False(next is AppMessage.VoiceStage or AppMessage.ConversationLine, $"The overlay was sent {next}");
        }
        while (next is not AppMessage.OverlayState);

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_AHotkeyInTheSettingsWithTheSwitchOn_RegistersItOnTheTraysWindow()
    {
        // Win is never held in a binding of the game's, so the defaults leave it free.
        var hotkey = new Hotkey("o", Ctrl: false, Alt: false, Shift: false, Win: true);
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, OverlayHotkey = hotkey, Overlay = true };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, $"Mags.Tests.{Guid.NewGuid():N}", events: null);

        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _tray.Held == hotkey);
        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_AHotkeyInTheSettingsWithTheSwitchOff_KeepsItUnregistered()
    {
        var hotkey = new Hotkey("o", Ctrl: false, Alt: false, Shift: false, Win: true);
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, OverlayHotkey = hotkey };
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(settings);
        using var app = Build(settings, $"Mags.Tests.{Guid.NewGuid():N}", events: null);

        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The overlay's hotkey was kept, not registered while the overlay is off", StringComparison.Ordinal));

        Assert.Null(_tray.Held);
        Assert.Equal(hotkey, store.Load().OverlayHotkey);
        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_AHotkeyAnotherProgramHolds_LetsItGoWithANote()
    {
        var hotkey = new Hotkey("o", Ctrl: false, Alt: false, Shift: false, Win: true);
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, OverlayHotkey = hotkey, Overlay = true };
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(settings);
        _tray.Registration = _ => HotkeyRegistration.Taken;
        using var app = Build(settings, $"Mags.Tests.{Guid.NewGuid():N}", events: null);

        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Eventually(() => _tray.Tooltips[^1].Contains("Overlay hotkey: cleared, since Windows refused it", StringComparison.Ordinal));
        Assert.Null(store.Load().OverlayHotkey);
        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_TheGameStartsWithTheSwitchOn_StartsTheUiForTheOverlayAndSendsTheGame()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null, 4242);

        await Eventually(() => _commands.Contains(UiStartedForOverlay));
        await using var ui = await ConnectUiAsync();
        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: 4242), await ReadUntilAsync<AppMessage.OverlayState>(ui));

        // As the game stops, the UI is told it follows none, and it ends.
        _process.Game = null;
        Assert.Equal(new AppMessage.OverlayState(On: true, ProcessId: null), await ReadUntilAsync<AppMessage.OverlayState>(ui));

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_TheGameStartsWithTheSwitchOff_StartsNoUi()
    {
        var run = _app.RunAsync();
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null, 4242);

        await Eventually(() => _tray.Tooltips.Any(t => t.StartsWith("Mags: recording (LIVE)\n", StringComparison.Ordinal)));
        Assert.DoesNotContain(UiStartedForOverlay, _commands);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task ToggleOverlay_OnWhileTheGameRuns_StartsTheUiForTheOverlay()
    {
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null, 4242);
        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(t => t.StartsWith("Mags: recording (LIVE)\n", StringComparison.Ordinal)));

        Commands.ToggleOverlay();

        await Eventually(() => _commands.Contains(UiStartedForOverlay));
        Assert.True(Commands.OverlayOn);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheUiGoesWhileTheGameRuns_StartsItAgainOnce()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, Overlay = true };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", null, 4242);
        var run = app.RunAsync();
        await Eventually(() => _commands.Contains(UiStartedForOverlay));

        var ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);
        await ui.DisposeAsync();
        await Eventually(() => _commands.Count(command => command == UiStartedForOverlay) == 2);

        // One that goes again is not started without end.
        ui = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(ui);
        await ui.DisposeAsync();

        // The dispatcher handles the connections in order, so the last's state comes after the going before it.
        await using var last = await ConnectUiAsync();
        await ReadUntilAsync<AppMessage.OverlayState>(last);
        Assert.Equal(2, _commands.Count(command => command == UiStartedForOverlay));

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetCallouts_WritesItAndSendsWhatWasWritten()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetCallouts(On: false), TestContext.Current.CancellationToken);

        Assert.Equal(new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await ReadAsync(ui));
        Assert.False(Commands.CalloutsOn);
        Assert.False(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().Callouts);
        Assert.Contains("The callouts were switched off", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetCallouts_AlreadyHeld_AnswersWithoutWriting()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetCallouts(On: true), TestContext.Current.CancellationToken);

        Assert.Equal(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await ReadAsync(ui));
        Assert.DoesNotContain("The callouts were switched", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetStartWithWindows_WritesTheRunKeyAndTheFileAndSendsWhatWasWritten()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetStartWithWindows(On: true), TestContext.Current.CancellationToken);

        Assert.True(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).StartWithWindows);
        Assert.True(Commands.StartsWithWindows);
        Assert.Equal("\"C:\\App\\Mags.exe\"", _key.Value);
        Assert.True(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().StartWithWindows);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetStartWithWindows_TheRunKeyRefused_SendsTheStateUnchanged()
    {
        _key.RefuseWrites = true;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetStartWithWindows(On: true), TestContext.Current.CancellationToken);

        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).StartWithWindows);
        Assert.False(Commands.StartsWithWindows);
        Assert.Contains("Start with Windows was left as it was, since the Run key can't be changed", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetStartWithWindows_AlreadyHeld_AnswersWithoutWriting()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetStartWithWindows(On: false), TestContext.Current.CancellationToken);

        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).StartWithWindows);
        Assert.Null(_key.Value);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheTrayTogglesStartWithWindows_SendsTheNewState()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.ToggleStartWithWindows();

        Assert.True(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).StartWithWindows);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetGameFolder_AChannelsFolder_WritesItAndSendsItWithoutLoggingIt()
    {
        var live = Directory.CreateDirectory(Path.Combine(_folder, "Game", "StarCitizen", "LIVE")).FullName;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetGameFolder(live), TestContext.Current.CancellationToken);

        var state = Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui));
        Assert.Equal((live, null), (state.GameFolder, state.GameFolderProblem));
        Assert.Equal(live, new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().GameFolder);
        Assert.Contains("The game's folder was set", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(live, _logText.ToString(), StringComparison.OrdinalIgnoreCase);

        await ui.WriteAsync(new UiMessage.SetGameFolder(null), TestContext.Current.CancellationToken);

        Assert.Null(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).GameFolder);
        Assert.Null(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().GameFolder);
        Assert.Contains("The game's folder was cleared", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetGameFolder_AnotherHostsFolder_KeepsNothingAndSaysWhy()
    {
        const string Remote = @"\\host\share\StarCitizen\LIVE";
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetGameFolder(Remote), TestContext.Current.CancellationToken);

        Assert.Null(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).GameFolder);
        Assert.Equal(new AppMessage.GameFolderRefused(GameFolderProblem.NotOnThisPc), await ReadAsync(ui));
        Assert.Null(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().GameFolder);
        Assert.Contains("The game's folder picked was not kept, since it is not on a drive of this PC", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("host", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_AFolderInTheFileRefused_IsSentWithWhyAndLoggedOnce()
    {
        var settings = new Settings { StartWithWindows = false, SetupSeen = true, GameFolder = @"\\host\share\StarCitizen\LIVE" };
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Save(settings);
        using var app = Build(settings, _pipeName, events: null);
        var run = app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await ConnectUiAsync();

        Assert.Equal(GameFolderProblem.NotOnThisPc, Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).GameFolderProblem);
        await Eventually(() => _logText.ToString().Contains("The game's folder in the settings is not used, since it is not on a drive of this PC", StringComparison.Ordinal));
        Assert.Equal(1, Count("The game's folder in the settings is not used"));
        Assert.DoesNotContain("host", _logText.ToString(), StringComparison.Ordinal);

        await app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheTrayTogglesCallouts_SendsTheNewState()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.ToggleCallouts();

        Assert.Equal(new AppMessage.SettingsState(Callouts: false, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await ReadAsync(ui));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetCallouts_TheSettingsCantBeWritten_SendsTheStateUnchanged()
    {
        // A folder where the file goes, so that the file can't replace it.
        File.Delete(Path.Combine(_folder, SettingsStore.FileName));
        Directory.CreateDirectory(Path.Combine(_folder, SettingsStore.FileName));
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetCallouts(On: false), TestContext.Current.CancellationToken);

        Assert.Equal(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await ReadAsync(ui));
        Assert.True(Commands.CalloutsOn);
        Assert.Contains("The callouts' setting was not kept, since the settings can't be written", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_MakeClips_MakesThemWithTheVoiceHeldAndTheOverviewFollows()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The speaking voice loaded", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.MakeClips(), TestContext.Current.CancellationToken);

        var started = await ReadUntilAsync<AppMessage.ActionStarted>(ui);
        Assert.Equal(ActionKind.MakeClips, started.Kind);
        Assert.Equal(new AppMessage.ActionEnded(started.Id, ActionKind.MakeClips, ActionOutcome.Done), await ReadUntilAsync<AppMessage.ActionEnded>(ui));
        Assert.True((await ReadUntilAsync<AppMessage.SetupState>(ui)).Speaking);
        Assert.Empty(new Mags.Voice.Speaking.ClipFiles(Path.Combine(_folder, Mags.Voice.Speaking.ClipFiles.FolderName)).Stale());
        Assert.Equal(1, _voiceLoader.Loads);

        // The speaker checks its clips again, so that the tray's note follows.
        await Eventually(() => _logText.ToString().Contains("Checked the clips again: none is missing", StringComparison.Ordinal));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TestSpeech_PlaysOnTheAppsOutputAndEndsDone()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The speaking voice loaded", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.TestSpeech(), TestContext.Current.CancellationToken);

        var started = await ReadUntilAsync<AppMessage.ActionStarted>(ui);
        Assert.Equal(new AppMessage.ActionEnded(started.Id, ActionKind.TestSpeech, ActionOutcome.Done), await ReadUntilAsync<AppMessage.ActionEnded>(ui));

        // The test's folder holds no clips, so a system sound stands in; the text goes through the voice the app holds.
        Assert.Contains("A system sound stood in for the clip say_again", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("sentences of Answer text", _logText.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, _voiceLoader.Loads);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TestSpeech_TheWindowCloses_CancelsIt()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The speaking voice loaded", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();
        _output.Playing.Reset();

        await ui.WriteAsync(new UiMessage.TestSpeech(), TestContext.Current.CancellationToken);
        var started = await ReadUntilAsync<AppMessage.ActionStarted>(ui);
        Assert.True(_output.Draining.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await ui.WriteAsync(new UiMessage.WindowClosed(), TestContext.Current.CancellationToken);

        Assert.Equal(new AppMessage.ActionEnded(started.Id, ActionKind.TestSpeech, ActionOutcome.Cancelled), await ReadUntilAsync<AppMessage.ActionEnded>(ui));
        _output.Playing.Set();

        await _app.ShutdownAsync();
        await run;
    }

    [Theory]
    [InlineData(0, ActionOutcome.Done)]
    [InlineData(1, ActionOutcome.Failed)]
    [InlineData(2, ActionOutcome.NoGameArchive)]
    public async Task Pipe_UpdateGameData_RunsTheChildWithTheGamesFolder_EndsByItsExitCode(int exitCode, ActionOutcome outcome)
    {
        var live = Directory.CreateDirectory(Path.Combine(_folder, "Game", "StarCitizen", "LIVE")).FullName;
        _process.Game = new RunningGame(Path.Combine(live, "Bin64", "StarCitizen.exe"), null);
        _launcher.Child = () => exitCode;
        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(tip => tip.StartsWith("Mags: recording (LIVE)", StringComparison.Ordinal)));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.UpdateGameData(), TestContext.Current.CancellationToken);

        var started = await ReadUntilAsync<AppMessage.ActionStarted>(ui);
        Assert.Equal(ActionKind.UpdateGameData, started.Kind);
        Assert.Equal(new AppMessage.ActionEnded(started.Id, ActionKind.UpdateGameData, outcome), await ReadUntilAsync<AppMessage.ActionEnded>(ui));

        // Each argument on its own, the folder as the app found it; neither the folder nor any output is logged.
        Assert.Equal(["game-data", "update", "--game-folder", live], Assert.Single(_launcher.Runs));
        var lines = _logText.ToString().Split('\n').Where(line => line.Contains("game data", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Contains(lines, line => line.Contains($"The game data's update exited with {exitCode}", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains(live, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("--game-folder", _logText.ToString(), StringComparison.Ordinal);
        Assert.Empty(_commands);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_UpdateGameData_TheStartRefused_EndsFailedByWindowsErrorAlone()
    {
        var live = Directory.CreateDirectory(Path.Combine(_folder, "Game", "StarCitizen", "LIVE")).FullName;
        _process.Game = new RunningGame(Path.Combine(live, "Bin64", "StarCitizen.exe"), null);
        _launcher.Child = () => throw new System.ComponentModel.Win32Exception(5);
        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(tip => tip.StartsWith("Mags: recording (LIVE)", StringComparison.Ordinal)));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.UpdateGameData(), TestContext.Current.CancellationToken);

        Assert.Equal(ActionOutcome.Failed, (await ReadUntilAsync<AppMessage.ActionEnded>(ui)).Outcome);
        Assert.Contains("The game data's update could not be started: error 5", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SwitchOnTelemetry_NoGameFolder_IsRefusedAndAddsNothing()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SwitchOnTelemetry(), TestContext.Current.CancellationToken);

        Assert.Equal(new AppMessage.ActionRefused(ActionKind.SwitchOnTelemetry, ActionRefusal.NoGameFolder), await ReadUntilAsync<AppMessage.ActionRefused>(ui));
        Assert.DoesNotContain("Telemetry's setup added", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Theory]
    [InlineData(null, "Done")]
    [InlineData("NotWritten", "NotWritten")]
    [InlineData("Failed", "Failed")]
    public void TelemetrySwitch_Outcome_FollowsTheFailure(string? failure, string outcome)
    {
        var result = new AddResult(0, Variable: false, failure is null ? null : Enum.Parse<AddFailure>(failure));

        Assert.Equal(Enum.Parse<ActionOutcome>(outcome), TelemetrySwitch.Outcome(result));
    }

    [Fact]
    public async Task Pipe_UpdateGameData_TheGamesFolderMissing_IsRefusedAndRunsNothing()
    {
        // The running game's folder is not there.
        _process.Game = new RunningGame(Path.Combine(_folder, "Gone", "StarCitizen", "LIVE", "Bin64", "StarCitizen.exe"), null);
        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(tip => tip.StartsWith("Mags: recording (LIVE)", StringComparison.Ordinal)));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.UpdateGameData(), TestContext.Current.CancellationToken);

        Assert.Equal(new AppMessage.ActionRefused(ActionKind.UpdateGameData, ActionRefusal.NoGameFolder), await ReadUntilAsync<AppMessage.ActionRefused>(ui));
        Assert.Empty(_launcher.Runs);
        Assert.Contains("was refused, since no game folder is found", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Connect_SendsTheGameDataState()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _tray.Tooltips.Any(tip => tip.Contains("Game data: not built yet", StringComparison.Ordinal)));
        await using var ui = await ConnectUiAsync();

        var state = await ReadUntilAsync<AppMessage.GameDataState>(ui);

        Assert.Equal(new AppMessage.GameDataState("LIVE", null, null, NeedsUpdate: true), state);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_KeyChanged_KeyRemoved_AnswersOffAndTheOverviewFollows()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        // The window removed the key in Credential Manager itself; the app is told its name alone.
        _keys.Keys.Clear();
        await ui.WriteAsync(new UiMessage.KeyChanged("anthropic"), TestContext.Current.CancellationToken);

        await Eventually(() => _logText.ToString().Contains("The window kept or removed an API key", StringComparison.Ordinal));
        Assert.False((await ReadUntilAsync<AppMessage.SetupState>(ui)).AnthropicKey);
        var log = _logText.ToString();
        Assert.Contains("Answers are off, since no Anthropic key is set", log, StringComparison.Ordinal);
        Assert.Equal(0, _keys.Reads);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_KeyChanged_ServiceNotKnown_ChangesNothing()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.KeyChanged("elsewhere"), TestContext.Current.CancellationToken);

        await Eventually(() => _logText.ToString().Contains("a service the app does not know, so nothing changed", StringComparison.Ordinal));
        Assert.DoesNotContain("elsewhere", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_MakeClipsAndTestSpeech_NoVoiceLoaded_AreRefused()
    {
        _voiceLoader.Present = false;
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The speaking voice's files are missing", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.MakeClips(), TestContext.Current.CancellationToken);
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.MakeClips, ActionRefusal.VoiceNotLoaded), await ReadUntilAsync<AppMessage.ActionRefused>(ui));

        await ui.WriteAsync(new UiMessage.TestSpeech(), TestContext.Current.CancellationToken);
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.TestSpeech, ActionRefusal.VoiceNotLoaded), await ReadUntilAsync<AppMessage.ActionRefused>(ui));
        Assert.Contains("The action MakeClips was refused, since the speaking voice is not loaded", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetDebriefs_WritesItAndSendsWhatWasWritten()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetDebriefs(On: false), TestContext.Current.CancellationToken);

        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).Debriefs);
        Assert.False(Commands.DebriefsOn);
        Assert.False(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().Debriefs);
        Assert.Contains("The debriefs were switched off", _logText.ToString(), StringComparison.Ordinal);

        // Asked for what is held: answered without a write.
        await ui.WriteAsync(new UiMessage.SetDebriefs(On: false), TestContext.Current.CancellationToken);

        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).Debriefs);
        Assert.Equal(1, Count("The debriefs were switched"));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetSilentMode_WritesIt_AndSaysTheVoiceStaysLoaded()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _logText.ToString().Contains("The speaking voice loaded", StringComparison.Ordinal));
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetSilentMode(On: true), TestContext.Current.CancellationToken);

        var state = await ReadUntilAsync<AppMessage.SettingsState>(ui);
        Assert.True(state.SilentMode);
        Assert.True(state.VoiceHeld);
        Assert.True(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().SilentMode);
        Assert.Contains("The silent mode is on", _logText.ToString(), StringComparison.Ordinal);

        // Refused whatever is loaded, so that it makes no sound.
        await ui.WriteAsync(new UiMessage.TestSpeech(), TestContext.Current.CancellationToken);
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.TestSpeech, ActionRefusal.SilentMode), await ReadUntilAsync<AppMessage.ActionRefused>(ui));

        await ui.WriteAsync(new UiMessage.SetSilentMode(On: false), TestContext.Current.CancellationToken);

        state = await ReadUntilAsync<AppMessage.SettingsState>(ui);
        Assert.False(state.SilentMode);
        Assert.False(state.VoiceHeld);
        Assert.Equal(1, _voiceLoader.Loads);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task RunAsync_SilentModeOn_LoadsNoSpeakingVoice_AndTheTraySaysSo()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true), SilentMode = true });

        var run = _app.RunAsync();
        await Eventually(() => _tray.Tooltips.Any(t => t.Contains("\nVoice ready, silent", StringComparison.Ordinal)));

        Assert.Equal(0, _voiceLoader.Loads);
        Assert.Contains("The silent mode is on", _logText.ToString(), StringComparison.Ordinal);

        // No voice to make them with, and none will load while the mode is on.
        await using var ui = await OpenUiAsync();
        await ui.WriteAsync(new UiMessage.MakeClips(), TestContext.Current.CancellationToken);
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.MakeClips, ActionRefusal.SilentMode), await ReadUntilAsync<AppMessage.ActionRefused>(ui));
        Assert.DoesNotContain(_tray.Tooltips, t => t.Contains("no speaking voice", StringComparison.Ordinal));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetRemarks_WritesItAndSendsWhatWasWritten()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();
        Assert.True(_app.RemarksWanted);

        await ui.WriteAsync(new UiMessage.SetRemarks(On: false), TestContext.Current.CancellationToken);

        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).Remarks);
        Assert.False(Commands.RemarksOn);
        Assert.False(_app.RemarksWanted);
        Assert.False(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().Remarks);
        Assert.Contains("The remarks were switched off", _logText.ToString(), StringComparison.Ordinal);

        // Asked for what is held: answered without a write.
        await ui.WriteAsync(new UiMessage.SetRemarks(On: false), TestContext.Current.CancellationToken);

        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).Remarks);
        Assert.Equal(1, Count("The remarks were switched"));

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheTrayTogglesRemarks_SendsTheNewState()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.ToggleRemarks();

        Assert.Equal(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false, Remarks: false), await ReadAsync(ui));
        Assert.False(Commands.RemarksOn);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_TheTrayTogglesDebriefs_SendsTheNewState()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        Commands.ToggleDebriefs();

        Assert.Equal(new AppMessage.SettingsState(Callouts: true, Debriefs: false, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false), await ReadAsync(ui));
        Assert.False(Commands.DebriefsOn);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetPlaybackDevice_AConnectedOne_WritesItUsesItAndNeverLogsIt()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetPlaybackDevice("{mixer}"), TestContext.Current.CancellationToken);

        Assert.Equal("{mixer}", (await ReadUntilAsync<AppMessage.PlaybackDevices>(ui)).Picked);
        Assert.Equal("{mixer}", new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().PlaybackDevice);
        await Eventually(() => _output.Device == "{mixer}");
        Assert.Contains("The app uses the playback device picked", _logText.ToString(), StringComparison.Ordinal);

        // Windows' default again.
        await ui.WriteAsync(new UiMessage.SetPlaybackDevice(null), TestContext.Current.CancellationToken);

        Assert.Null((await ReadUntilAsync<AppMessage.PlaybackDevices>(ui)).Picked);
        Assert.Null(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().PlaybackDevice);
        await Eventually(() => _output.Device is null);
        Assert.Contains("The app uses Windows' default playback device", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("mixer", _logText.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Speakers", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetPlaybackDevice_NotConnected_KeepsNothingAndSendsTheListAgain()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetPlaybackDevice("{unplugged}"), TestContext.Current.CancellationToken);

        Assert.Null(Assert.IsType<AppMessage.PlaybackDevices>(await ReadAsync(ui)).Picked);
        Assert.Null(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().PlaybackDevice);
        Assert.Contains("The playback device picked was not kept, since it is not connected", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("unplugged", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetMicrophone_AConnectedOne_WritesItUsesItAndNeverLogsIt()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetMicrophone("{desk}"), TestContext.Current.CancellationToken);

        Assert.Equal("{desk}", (await ReadUntilAsync<AppMessage.Microphones>(ui)).Picked);
        Assert.Equal("{desk}", new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().Microphone);
        await Eventually(() => _microphone.Used == "{desk}");
        Assert.Contains("The app uses the microphone picked", _logText.ToString(), StringComparison.Ordinal);

        // Windows' communications default again.
        await ui.WriteAsync(new UiMessage.SetMicrophone(null), TestContext.Current.CancellationToken);

        Assert.Null((await ReadUntilAsync<AppMessage.Microphones>(ui)).Picked);
        Assert.Null(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().Microphone);
        await Eventually(() => _microphone.Used is null);
        Assert.Contains("The app uses Windows' default microphone", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("desk", _logText.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Headset", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_SetMicrophone_NotConnected_KeepsNothingAndSendsTheListAgain()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        await ui.WriteAsync(new UiMessage.SetMicrophone("{unplugged}"), TestContext.Current.CancellationToken);

        Assert.Null(Assert.IsType<AppMessage.Microphones>(await ReadAsync(ui)).Picked);
        Assert.Null(new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load().Microphone);
        Assert.Null(_microphone.Used);
        Assert.Contains("The microphone picked was not kept, since it is not connected", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("unplugged", _logText.ToString(), StringComparison.Ordinal);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_ThePickedMicrophoneGoesMissing_SendsTheMicrophonesAgain()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();
        await ui.WriteAsync(new UiMessage.SetMicrophone("{desk}"), TestContext.Current.CancellationToken);
        Assert.Equal("{desk}", (await ReadUntilAsync<AppMessage.Microphones>(ui)).Picked);

        // Unplugged, then found missing by a press.
        _microphones = [new("{headset}", "Headset", IsDefault: true)];
        _microphone.PickedMissing = true;

        var sent = await ReadUntilAsync<AppMessage.Microphones>(ui);
        Assert.Equal("{desk}", sent.Picked);
        Assert.Equal([new DeviceOption("{headset}", "Headset", IsDefault: true)], sent.Devices);

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task LoadVoice_UsesTheMicrophonePickedBeforeTheStartAndMeanwhile()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true), Microphone = "{desk}" });
        var run = _app.RunAsync();
        await Eventually(() => _microphone.Used == "{desk}");

        // A pick written to the file while the app runs takes effect at the next press.
        store.Update(settings => settings with { Microphone = "{headset}" });
        await Eventually(() => _microphone.Used == "{headset}");

        await _app.ShutdownAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Tooltip_ThePickedMicrophoneMissing_SaysSoUntilItIsBack()
    {
        var store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        store.Save(new Settings { StartWithWindows = false, SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true), Microphone = "{desk}" });
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice ready, clips missing\nGame data: not built yet", StringComparison.Ordinal));

        // An open found it missing, so push-to-talk listened on Windows' default.
        _microphone.PickedMissing = true;
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice ready, clips missing, the microphone picked is missing\nGame data: not built yet", StringComparison.Ordinal));

        // The settings read again keep the note, since the pick is the same.
        Commands.ToggleCallouts();
        await Eventually(() => !Commands.CalloutsOn);
        Assert.True(_microphone.PickedMissing);

        _microphone.PickedMissing = false;
        await Eventually(() => _tray.Tooltips[^1].EndsWith("\nVoice ready, clips missing\nGame data: not built yet", StringComparison.Ordinal));

        await _app.ShutdownAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Pipe_ThePickChangedInTheFile_SendsTheDevicesAgain()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();

        // As voice output writes it.
        new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Update(settings => settings with { PlaybackDevice = "{mixer}" });

        Assert.Equal("{mixer}", (await ReadUntilAsync<AppMessage.PlaybackDevices>(ui)).Picked);
        await Eventually(() => _output.Device == "{mixer}");

        await _app.ShutdownAsync();
        await run;
    }

    [Fact]
    public async Task Pipe_ASettingChanged_ListsNoDevices()
    {
        var run = _app.RunAsync();
        await _tray.Started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await using var ui = await OpenUiAsync();
        _devices = null;

        Commands.ToggleCallouts();
        Commands.ToggleDebriefs();

        // Only the two settings, with no list between them, though the devices would now differ.
        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).Callouts);
        Assert.False(Assert.IsType<AppMessage.SettingsState>(await ReadAsync(ui)).Debriefs);

        await _app.ShutdownAsync();
        await run;
    }

    /// <summary>Connects as the UI does, and reads the nine messages the app sends a UI that connects.</summary>
    private async Task<UiEnd> OpenUiAsync()
    {
        var ui = await ConnectUiAsync();
        for (var i = 0; i < 9; i++)
        {
            await ReadAsync(ui);
        }

        return ui;
    }

    /// <summary>Connects to the app's pipe as the UI does, trying until the app serves it.</summary>
    private async Task<UiEnd> ConnectUiAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            switch (await new PipeClient(_pipeName).ConnectAsync(TestContext.Current.CancellationToken))
            {
                case HandshakeOpened { End: var end }:
                    return end;
                case HandshakeRefused { Reason: var reason }:
                    Assert.Fail($"The app refused the UI: {reason}");
                    break;
                default:
                    Assert.True(DateTime.UtcNow < deadline, "The app's pipe was not reached in 10 seconds.");
                    await Task.Delay(20, TestContext.Current.CancellationToken);
                    break;
            }
        }
    }

    /// <summary>Reads what the app sends until a message of <typeparamref name="T"/>.</summary>
    private static async Task<T> ReadUntilAsync<T>(UiEnd ui)
        where T : AppMessage
    {
        while (true)
        {
            if (await ReadAnyAsync(ui) is T found)
            {
                return found;
            }
        }
    }

    /// <summary>A network on which every host answers 404, so that a download fails without leaving the PC.</summary>
    private sealed class NoHost : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { RequestMessage = request });
    }

    private static async Task<AppMessage?> ReadAsync(UiEnd ui)
    {
        while (true)
        {
            // The Status page's states follow voice's load and the telemetry's check, which come when they come, so they
            // are read only by a test that asks for them, as the overlay panels' entries and readings are.
            var message = await ReadAnyAsync(ui);
            if (message is not (AppMessage.VoiceState or AppMessage.TelemetryState or AppMessage.PanelsState
                or AppMessage.HydrogenReading or AppMessage.TripFuelReading or AppMessage.EarningsReading))
            {
                return message;
            }
        }
    }

    /// <summary>The next <paramref name="count"/> stages and lines of the conversation the app sends, in order.</summary>
    private static async Task<List<AppMessage>> ReadVoiceAsync(UiEnd ui, int count)
    {
        var found = new List<AppMessage>();
        while (found.Count < count)
        {
            if (await ReadAnyAsync(ui) is { } message && message is AppMessage.VoiceStage or AppMessage.ConversationLine)
            {
                found.Add(message);
            }
        }

        return found;
    }

    /// <summary>The app's next message, whatever it is.</summary>
    private static async Task<AppMessage?> ReadAnyAsync(UiEnd ui) =>
        await ui.ReadAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    /// <summary>The app's commands, as the tray was given them when it started.</summary>
    private IAppCommands Commands => _tray.Commands ?? throw new InvalidOperationException("The tray has not started.");

    private int Count(string text)
    {
        var count = 0;
        for (var at = _logText.ToString().IndexOf(text, StringComparison.Ordinal); at >= 0; at = _logText.ToString().IndexOf(text, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static async Task Eventually(Func<bool> condition, TimeSpan? within = null)
    {
        var wait = within ?? TimeSpan.FromSeconds(10);
        var deadline = DateTime.UtcNow + wait;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, $"The condition was not met in {wait.TotalSeconds} seconds.");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private sealed class FakeTray : ITray
    {
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _tooltips = [];

        public Task Started => _started.Task;

        public bool Closed => _closed.Task.IsCompleted;

        public bool FailToRun { get; set; }

        public IAppCommands? Commands { get; private set; }

        public IReadOnlyList<string> Tooltips
        {
            get
            {
                lock (_tooltips)
                {
                    return [.. _tooltips];
                }
            }
        }

        public void Run(string tooltip, IAppCommands commands)
        {
            if (FailToRun)
            {
                throw new InvalidOperationException("No window.");
            }

            Commands = commands;
            SetTooltip(tooltip);
            commands.TrayReady();
            _started.SetResult();
            _closed.Task.Wait();
        }

        /// <summary>How a registration ends: as Windows would answer, made up.</summary>
        public Func<Hotkey, HotkeyRegistration> Registration { get; set; } = _ => HotkeyRegistration.Registered;

        /// <summary>The hotkey held, as a made-up Windows holds it.</summary>
        public Hotkey? Held { get; private set; }

        public HotkeyRegistration Register(Hotkey hotkey)
        {
            var registration = Registration(hotkey);
            if (registration == HotkeyRegistration.Registered)
            {
                Held = hotkey;
            }

            return registration;
        }

        public void Unregister() => Held = null;

        public void SetTooltip(string text)
        {
            lock (_tooltips)
            {
                _tooltips.Add(text);
            }
        }

        public void Close() => _closed.TrySetResult();
    }

    private sealed class FakeLauncher(List<string> folders, List<string> commands) : ILauncher
    {
        /// <summary>The child processes run, each by its arguments.</summary>
        public List<IReadOnlyList<string>> Runs { get; } = [];

        /// <summary>What a child run gives: its exit code, or throws as a start Windows refused.</summary>
        public Func<int> Child { get; set; } = () => 0;

        /// <summary>The processes the right to take the foreground was asked for, each by its ID.</summary>
        public List<int> FrontPassed { get; } = [];

        public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellation)
        {
            Runs.Add(arguments);
            return Task.FromResult(Child());
        }

        public string? PassTheFront(int processId)
        {
            lock (FrontPassed)
            {
                FrontPassed.Add(processId);
            }

            return "Windows refused it with error 5";
        }

        public void OpenFolder(string folder) => folders.Add(folder);

        /// <summary>
        /// Kept among the commands as <see cref="UiStarted"/>, or <see cref="UiStartedForOverlay"/>, with the page
        /// and " behind" when it is not activated.
        /// </summary>
        public string? OpenUi(bool overlay, AppMessage.ShowPage? page = null, bool activate = true, AppMessage.ShowReport? report = null)
        {
            var at = page switch
            {
                { Section: { } section } => $" at {page.Page.Name}#{section.Name}",
                { } shown => $" at {shown.Page.Name}",
                null => "",
            };
            commands.Add((overlay ? UiStartedForOverlay : UiStarted) + at + (report is null ? "" : report.Unplaced ? " with the unplaced entries" : " with the report") + (activate ? "" : " behind"));
            return null;
        }
    }
}

/// <summary>
/// A named mutex held on a thread of its own, as a running UI holds its single instance, until it is disposed.
/// </summary>
internal sealed class HeldMutex : IDisposable
{
    private readonly ManualResetEventSlim _release = new();
    private readonly Thread _thread;
    private bool _disposed;

    public HeldMutex(string name)
    {
        using var held = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            using var mutex = new Mutex(initiallyOwned: true, name);
            held.Set();
            _release.Wait();
            mutex.ReleaseMutex();
        });
        _thread.Start();
        held.Wait();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _release.Set();
        _thread.Join();
        _release.Dispose();
    }
}

internal sealed class FakeRunKey : IRunKey
{
    /// <summary>The key's values by name.</summary>
    public Dictionary<string, string> Values { get; } = [];

    /// <summary>The app's own value, <see cref="StartWithWindows.ValueName"/>.</summary>
    public string? Value
    {
        get => Get(StartWithWindows.ValueName);
        set
        {
            if (value is null)
            {
                Values.Remove(StartWithWindows.ValueName);
            }
            else
            {
                Values[StartWithWindows.ValueName] = value;
            }
        }
    }

    /// <summary>Whether a write to the key is refused, as Windows refuses one it does not allow.</summary>
    public bool RefuseWrites { get; set; }

    public string? Get(string name) => Values.GetValueOrDefault(name);

    public void Set(string name, string value)
    {
        Refuse();
        Values[name] = value;
    }

    public void Remove(string name)
    {
        Refuse();
        Values.Remove(name);
    }

    private void Refuse()
    {
        if (RefuseWrites)
        {
            throw new UnauthorizedAccessException("refused");
        }
    }
}
