using System.ComponentModel;
using System.Windows.Input;
using Mags.Keys;
using Mags.Protocol;
using MagsUI.Pages;

namespace MagsUI;

/// <summary>
/// What the settings window shows, which it binds to with compiled bindings (docs/app-ui.md): the
/// pages in their order, the page shown, the link's sentence and the settings' state (<see cref="StatusModel"/>), and
/// the first start's walk.
/// While the app's setup state says the player has not seen the window, the walk is offered: "Next" on the overview
/// opens the first step, and "Next" and "Skip" on each step open the next, until the last returns to the overview.
/// </summary>
internal sealed class SettingsModel : INotifyPropertyChanged
{
    private readonly SettingUpModel _settingUp;
    private PageModel _current;
    private bool _walking;
    private bool _walked;
    private bool _setupSeenOwed;

    // The setup's state the app last sent since the window connected; null while it waits for one.
    private AppMessage.SetupState? _setup;

    /// <param name="status">The link's sentence and the settings' state.</param>
    /// <param name="keys">Where the API keys are kept, which the Anthropic Key page writes to and deletes from.</param>
    public SettingsModel(StatusModel status, IKeyStore keys)
    {
        Status = status;
        _settingUp = new SettingUpModel((page, section) => Show(page, section));
        GameTelemetry = new GameTelemetryModel(Actions, Show);
        StatusPage = new StatusPageModel(GameTelemetry, Show);
        General = new GeneralModel(status);
        VoiceFiles = new VoiceFilesModel(Actions);
        PushToTalk = new PushToTalkModel(status, Actions);
        VoiceChat = new VoiceChatModel(Actions);
        KeyBindings = new KeyBindingsModel(PushToTalk, VoiceChat, Overlay);
        Audio = new AudioModel(status, Actions);
        AnthropicKey = new AnthropicKeyModel(keys);
        GameData = new GameDataModel(Actions);
        About = new AboutModel(BuildVersion.Informational, NoticesFile.Read);
        Pages =
        [
            _settingUp,
            StatusPage,
            GameTelemetry,
            VoiceFiles,
            KeyBindings,
            Audio,
            AnthropicKey,
            GameData,
            Phrases,
            Notes,
            General,
            About,
        ];
        _current = StatusPage;
        Next = new RelayCommand(Advance);
        Skip = new RelayCommand(Advance);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The link's sentence and the settings' state.</summary>
    public StatusModel Status { get; }

    /// <summary>The action the app runs for the window, which disables the pages' others while it runs.</summary>
    public ActionModel Actions { get; } = new();

    /// <summary>The pages, in order (docs/app-ui.md "The Settings Window").</summary>
    public IReadOnlyList<PageModel> Pages { get; }

    /// <summary>The overview.</summary>
    public SettingUpModel SettingUp => _settingUp;

    /// <summary>Status, which informs and is not a step.</summary>
    public StatusPageModel StatusPage { get; }

    /// <summary>Game Telemetry, the first step, whose "Switch on" asks the app to add what telemetry needs.</summary>
    public GameTelemetryModel GameTelemetry { get; }

    /// <summary>
    /// Whether the opening page is still to be chosen from the first setup state that comes: set as the window opens
    /// with no page asked for, and cleared by the choice or by any page shown before it, so that a page asked for or
    /// picked is never replaced.
    /// </summary>
    public bool Choosing { get; private set; }

    /// <summary>Voice Files, whose downloads the player consents to.</summary>
    public VoiceFilesModel VoiceFiles { get; }

    /// <summary>Key Bindings, every key the app uses, in its three sections.</summary>
    public KeyBindingsModel KeyBindings { get; }

    /// <summary>Key Bindings' Push-to-Talk, whose buttons the player picks.</summary>
    public PushToTalkModel PushToTalk { get; }

    /// <summary>Key Bindings' Chat Mute Key, whose mute key the player picks, sends and tests.</summary>
    public VoiceChatModel VoiceChat { get; }

    /// <summary>Audio, whose microphone, playback device and switches the player sets.</summary>
    public AudioModel Audio { get; }

    /// <summary>Anthropic Key, whose key the player keeps or removes in Credential Manager.</summary>
    public AnthropicKeyModel AnthropicKey { get; }

    /// <summary>Game Data, whose store of places the player updates.</summary>
    public GameDataModel GameData { get; }

    /// <summary>About, the version, the links and the notices, last.</summary>
    public AboutModel About { get; }

    /// <summary>Key Bindings' Overlay Hotkey, whose hotkey the player picks.</summary>
    public OverlayHotkeyModel Overlay { get; } = new();

    /// <summary>Phrases, the fixed phrases whose action has no key.</summary>
    public PhrasesModel Phrases { get; } = new();

    /// <summary>Mags's Notes, which the player reads and erases.</summary>
    public NotesModel Notes { get; } = new();

    /// <summary>General, whose folder the player picks.</summary>
    public GeneralModel General { get; }

    /// <summary>The page shown; set by the list of pages as the player picks one.</summary>
    public PageModel Current
    {
        get => _current;
        set
        {
            // The list sets null as its items are replaced, which none here are; the page stays.
            if (value is null || ReferenceEquals(_current, value))
            {
                return;
            }

            // A page shown before the opening page is chosen, as one the player picked, is never replaced by the choice.
            Choosing = false;

            // A key typed and not kept is cleared as its page is left (DATA-25).
            if (_current is AnthropicKeyModel key)
            {
                key.Left();
            }

            // A section asked for and not yet brought into view is forgotten as the page goes, so that a later plain
            // visit opens at its top.
            if (value is not KeyBindingsModel)
            {
                KeyBindings.TakeAsked();
            }

            _current = value;
            Raise(nameof(Current));
            if (value is VoiceFilesModel files)
            {
                files.Opened();
            }

            if (value is PhrasesModel phrases)
            {
                phrases.Opened();
            }

            if (value is NotesModel notes)
            {
                notes.Opened();
            }

            Raise(nameof(ShowsWalk));
        }
    }

    /// <summary>Whether the first start's walk is under way.</summary>
    public bool Walking
    {
        get => _walking;
        private set
        {
            if (_walking == value)
            {
                return;
            }

            _walking = value;
            Raise(nameof(Walking));
            Raise(nameof(ShowsWalk));
        }
    }

    /// <summary>Whether the page shows "Next" and "Skip": during the walk, on the overview and on each step.</summary>
    public bool ShowsWalk => Walking && (_current.IsStep || _current.Page == SettingsPage.SettingUp);

    /// <summary>Opens the next step, as the step was done.</summary>
    public ICommand Next { get; }

    /// <summary>Opens the next step, leaving this one as it is.</summary>
    public ICommand Skip { get; }

    /// <summary>
    /// Shows <paramref name="page"/>, at Key Bindings' <paramref name="section"/> when one is named, as the app's
    /// <c>showPage</c>, <c>--page</c> and <c>--section</c>, or a line on the overview asks.
    /// </summary>
    public void Show(SettingsPage page, KeySection? section)
    {
        Current = Pages.First(p => p.Page == page);
        if (page != SettingsPage.KeyBindings)
        {
            return;
        }

        if (section is { } asked)
        {
            KeyBindings.ShowSection(asked);
        }
        else
        {
            KeyBindings.TakeAsked();
        }
    }

    /// <summary>Shows <paramref name="page"/> at its top.</summary>
    public void Show(SettingsPage page) => Show(page, section: null);

    /// <summary>
    /// The window opens (docs/app-ui.md "The Settings Window"): at <paramref name="page"/> and its
    /// <paramref name="section"/> when one is asked for, shown as it is; otherwise at the page the setup's state
    /// chooses, at once when the app has sent one since the window last connected, and else at Status until the first
    /// one comes.
    /// </summary>
    public void Opening(SettingsPage? page, KeySection? section = null)
    {
        if (page is { } asked)
        {
            Show(asked, section);
            Choosing = false;
            return;
        }

        if (_setup is { } setup)
        {
            Choose(setup);
            return;
        }

        Show(SettingsPage.Status);
        Choosing = true;
    }

    /// <summary>
    /// The opening page for <paramref name="setup"/>: Setting Up while the setup is not seen or a step that counts is
    /// not done, else Status.
    /// </summary>
    public static SettingsPage OpeningPage(AppMessage.SetupState setup) =>
        !setup.Seen || SettingUpModel.StepsLeft(setup) > 0 ? SettingsPage.SettingUp : SettingsPage.Status;

    /// <summary>Shows the opening page <paramref name="setup"/> chooses, which ends the choosing.</summary>
    private void Choose(AppMessage.SetupState setup)
    {
        Show(OpeningPage(setup));
        Choosing = false;
    }

    /// <summary>
    /// Shows the setup's state the app sent; null when none has come since the window last connected. A state not seen
    /// offers the walk, once per process, and owes the app a <c>setupSeen</c> once the window closes.
    /// </summary>
    public void ShowSetup(AppMessage.SetupState? state)
    {
        _setup = state;
        if (Choosing && state is not null)
        {
            Choose(state);
        }

        _settingUp.Show(state);
        StatusPage.ShowSetup(state);
        Audio.ShowSetup(state);
        AnthropicKey.ShowSetup(state);
        if (state is { Seen: false })
        {
            _setupSeenOwed = true;
            if (!_walked)
            {
                _walked = true;
                Walking = true;
            }
        }
    }

    /// <summary>
    /// The window closed: whether the app is to be sent <c>setupSeen</c>, since it opened while the setup was not
    /// seen, whether the player finished the walk or left it; true once, and the walk ends.
    /// </summary>
    public bool WindowClosed()
    {
        Walking = false;
        AnthropicKey.Left();
        KeyBindings.TakeAsked();
        var owed = _setupSeenOwed;
        _setupSeenOwed = false;
        return owed;
    }

    /// <summary>Opens the step after the one shown, or, after the last, the overview, which ends the walk.</summary>
    private void Advance()
    {
        var next = _current.Page switch
        {
            SettingsPage.SettingUp => SettingsPage.GameTelemetry,
            >= SettingsPage.GameTelemetry and < SettingsPage.GameData => _current.Page + 1,
            _ => SettingsPage.SettingUp,
        };
        if (next == SettingsPage.SettingUp)
        {
            Walking = false;
        }

        Show(next);
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
