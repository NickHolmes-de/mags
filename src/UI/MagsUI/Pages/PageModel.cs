using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// A page of the settings window (docs/app-ui.md "The Settings Window"), which the window shows through the data
/// template of its type, with compiled bindings.
/// </summary>
/// <param name="page">Which page it is.</param>
internal abstract class PageModel(SettingsPage page)
{
    /// <summary>Which page it is.</summary>
    public SettingsPage Page { get; } = page;

    /// <summary>The page's title, as the list of pages and the overview name it.</summary>
    public string Title => TitleOf(Page);

    /// <summary>Whether it is one of the setup's steps, which the first start walks in order.</summary>
    public bool IsStep => Page is >= SettingsPage.GameTelemetry and <= SettingsPage.GameData;

    /// <summary>The title of <paramref name="page"/>.</summary>
    public static string TitleOf(SettingsPage page) => page switch
    {
        SettingsPage.SettingUp => "Setting Up",
        SettingsPage.Status => "Status",
        SettingsPage.GameTelemetry => "Game Telemetry",
        SettingsPage.VoiceFiles => "Voice Files",
        SettingsPage.KeyBindings => "Key Bindings",
        SettingsPage.Audio => "Audio",
        SettingsPage.AnthropicKey => "Anthropic Key",
        SettingsPage.GameData => "Game Data",
        SettingsPage.Phrases => "Phrases",
        SettingsPage.Notes => "Mags's Notes",
        SettingsPage.General => "General",
        SettingsPage.About => "About",
        _ => page.ToString(),
    };

    /// <summary>The title of Key Bindings' <paramref name="section"/>, as the page and the overview name it.</summary>
    public static string TitleOf(KeySection section) => section switch
    {
        KeySection.PushToTalk => "Push-to-Talk",
        KeySection.ChatMuteKey => "Chat Mute Key",
        KeySection.OverlayHotkey => "Overlay Hotkey",
        _ => section.ToString(),
    };
}

/// <summary>
/// A section of Key Bindings (docs/app-ui.md "The Settings Window"), which the page shows through the
/// view of its type, under its title.
/// </summary>
/// <param name="section">Which section it is.</param>
internal abstract class SectionModel(KeySection section)
{
    /// <summary>Which section it is.</summary>
    public KeySection Section { get; } = section;

    /// <summary>The section's title.</summary>
    public string Title => PageModel.TitleOf(Section);
}

/// <summary>
/// Key Bindings (docs/app-ui.md "The Settings Window"): every key the app uses, in three sections, each
/// its own model and view: the push-to-talk buttons, the chat's mute key, and the overlay's hotkey. A section asked
/// for is brought into view by the page's view.
/// </summary>
internal sealed class KeyBindingsModel(PushToTalkModel pushToTalk, VoiceChatModel chatMuteKey, OverlayHotkeyModel overlayHotkey)
    : PageModel(SettingsPage.KeyBindings)
{
    /// <summary>The push-to-talk buttons, private and shared.</summary>
    public PushToTalkModel PushToTalk { get; } = pushToTalk;

    /// <summary>The chat's mute key, with Discord's steps, its send and its test.</summary>
    public VoiceChatModel ChatMuteKey { get; } = chatMuteKey;

    /// <summary>The overlay's hotkey.</summary>
    public OverlayHotkeyModel OverlayHotkey { get; } = overlayHotkey;

    private KeySection? _asked;

    /// <summary>
    /// Raised each time a section is asked for, even one asked for before, so that a view already shown brings it into
    /// view; a view shown after the ask takes it as it loads.
    /// </summary>
    public event Action? SectionAsked;

    /// <summary>Asks the view to bring <paramref name="section"/> into view, once.</summary>
    public void ShowSection(KeySection section)
    {
        _asked = section;
        SectionAsked?.Invoke();
    }

    /// <summary>The section asked for and not yet brought into view, which is then forgotten; null for none.</summary>
    public KeySection? TakeAsked()
    {
        var asked = _asked;
        _asked = null;
        return asked;
    }
}

/// <summary>
/// General: Start with Windows, and the game's folder for when Windows refuses the process's path, picked with the
/// folder dialog, which the view opens, or cleared. Debug logging and the update feed stay in the settings file alone.
/// </summary>
/// <param name="settings">The settings' state the page shows and changes.</param>
internal sealed class GeneralModel(StatusModel settings) : PageModel(SettingsPage.General)
{
    /// <summary>The settings' state the page shows and changes.</summary>
    public StatusModel Settings { get; } = settings;

    /// <summary>Raised with the folder the player picked, or null when they cleared it.</summary>
    public event Action<string?>? GameFolderRequested;

    /// <summary>Clears the folder set.</summary>
    public ICommand ClearGameFolder => field ??= new RelayCommand(() => GameFolderRequested?.Invoke(null));

    /// <summary>The player picked <paramref name="folder"/> in the folder dialog; asks the app to keep it.</summary>
    public void GameFolderPicked(string folder) => GameFolderRequested?.Invoke(folder);

    /// <summary>The folder dialog failed: the page says so, and the folder stays as it was.</summary>
    public void PickFailed() => Settings.ShowGameFolderPickFailed();
}
