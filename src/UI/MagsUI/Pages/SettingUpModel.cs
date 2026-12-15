using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Setting Up, the overview (docs/app-ui.md "The Settings Window"): each step with its state from the app's
/// <see cref="AppMessage.SetupState"/>, and for each step not done what the app is without it.
/// Key Bindings has a line for each of its sections, with its own state. Each line opens its page, at its section, in
/// one click.
/// </summary>
internal sealed class SettingUpModel : PageModel
{
    /// <param name="open">Opens a step's page, at its section where it has one.</param>
    public SettingUpModel(Action<SettingsPage, KeySection?> open)
        : base(SettingsPage.SettingUp) =>
        Steps =
        [
            new(SettingsPage.GameTelemetry, null, state => state.GameTelemetry, "Without it: the app records from Game.log alone, with no balance and no fuel.", open),
            new(SettingsPage.VoiceFiles, null, state => state.VoiceFiles, "Without them: no listening. The app records and reports as without voice.", open),
            new(SettingsPage.KeyBindings, KeySection.PushToTalk, state => state.PushToTalk, "Without one: no spoken command or question.", open),

            // The app can't see whether the chat mutes, so the line has no state of its own.
            new(SettingsPage.KeyBindings, KeySection.ChatMuteKey, null, "The app can't see whether the chat mutes: until the key is bound in the chat, a private command is heard by the chat.", open),
            new(SettingsPage.KeyBindings, KeySection.OverlayHotkey, state => state.Overlay, "Without it: no interactive mode.", open),
            new(SettingsPage.AnthropicKey, null, state => state.AnthropicKey, "Without it: no answers to questions and no debriefs from the LLM. Fixed phrases and callouts work.", open),
            new(SettingsPage.GameData, null, state => state.GameData, "Without it: stops unnamed, and no answer about a place.", open),
        ];

    /// <summary>The steps' lines, in the first start's order.</summary>
    public IReadOnlyList<StepModel> Steps { get; }

    /// <summary>Shows the setup's state the app sent; null when none has come since the window last connected.</summary>
    public void Show(AppMessage.SetupState? state)
    {
        foreach (var step in Steps)
        {
            step.Show(state);
        }
    }

    /// <summary>
    /// How many of the steps that count are not done (docs/app-ui.md "The Settings Window"): those without which part of the
    /// app does not work. The chat's mute key is never marked done, and the overlay's hotkey only adds a way the tray
    /// gives, so neither counts.
    /// </summary>
    public static int StepsLeft(AppMessage.SetupState state) =>
        new[] { state.GameTelemetry, state.VoiceFiles, state.PushToTalk, state.AnthropicKey, state.GameData }.Count(done => !done);
}

/// <summary>
/// One line on the overview: its title, its state, and what the app is without it while it is not done. A line whose
/// state the app can't see, as the chat's mute key, always says to check it.
/// </summary>
internal sealed class StepModel : INotifyPropertyChanged
{
    private const string ToCheck = "Check it in your chat";

    private readonly Func<AppMessage.SetupState, bool>? _done;
    private string _state;
    private bool _showsWithout;

    /// <param name="page">The step's page.</param>
    /// <param name="section">Key Bindings' section the line stands for; null for a page of its own.</param>
    /// <param name="done">Whether the step is done in a state; null when the app can't see it.</param>
    /// <param name="without">What the app is without the step.</param>
    /// <param name="open">Opens the step's page, at its section.</param>
    public StepModel(SettingsPage page, KeySection? section, Func<AppMessage.SetupState, bool>? done, string without, Action<SettingsPage, KeySection?> open)
    {
        Page = page;
        Section = section;
        _done = done;
        Without = without;
        Open = new RelayCommand(() => open(page, section));
        (_state, _showsWithout) = done is null ? (ToCheck, true) : (Unknown, false);
    }

    /// <summary>The state's text before the app has sent the setup's state.</summary>
    public const string Unknown = "Not known yet";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The step's page.</summary>
    public SettingsPage Page { get; }

    /// <summary>Key Bindings' section the line stands for; null for a page of its own.</summary>
    public KeySection? Section { get; }

    /// <summary>The line's title: its section's, or its page's.</summary>
    public string Title => Section is { } section ? PageModel.TitleOf(section) : PageModel.TitleOf(Page);

    /// <summary>What the app is without the step.</summary>
    public string Without { get; }

    /// <summary>Opens the step's page, at its section.</summary>
    public ICommand Open { get; }

    /// <summary>The step's state: done, not done, or for a step the app can't see, to check in the chat.</summary>
    public string State
    {
        get => _state;
        private set
        {
            if (_state == value)
            {
                return;
            }

            _state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        }
    }

    /// <summary>Whether what the app is without the step is shown: while it is not done, and always for one the app can't see.</summary>
    public bool ShowsWithout
    {
        get => _showsWithout;
        private set
        {
            if (_showsWithout == value)
            {
                return;
            }

            _showsWithout = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowsWithout)));
        }
    }

    /// <summary>
    /// Shows the step's state in <paramref name="state"/>; null when the app's state is not known. A step the app
    /// can't see is always to check in the chat, whatever the state.
    /// </summary>
    public void Show(AppMessage.SetupState? state)
    {
        (State, ShowsWithout) = (_done, state) switch
        {
            (null, _) => (ToCheck, true),
            (_, null) => (Unknown, false),
            ({ } done, { } known) when done(known) => ("Done", false),
            _ => ("Not done", true),
        };
    }
}
