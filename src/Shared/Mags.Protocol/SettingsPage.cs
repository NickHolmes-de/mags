using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A page of the settings window, in order (docs/app-ui.md "The Settings Window"): the overview, Status, the
/// setup's steps in the first start's order, then Phrases, Notes, General and About. Written as its camelCase name, in a message and after
/// <see cref="Contract.PageArgument"/>.
/// </summary>
[JsonConverter(typeof(SettingsPageConverter))]
public enum SettingsPage
{
    /// <summary>Setting Up, the overview: each step with its state.</summary>
    SettingUp,

    /// <summary>Status: the link, the game, telemetry, what the build offers, voice, the ledger and the setup left.</summary>
    Status,

    /// <summary>The game's telemetry service, switched on at the player's click.</summary>
    GameTelemetry,

    /// <summary>The voice's files and their downloads.</summary>
    VoiceFiles,

    /// <summary>Every key the app uses, in its sections (<see cref="KeySection"/>).</summary>
    KeyBindings,

    /// <summary>The microphone, the playback device, the clips, the test speech, and the callouts, the debriefs and Mags's remarks.</summary>
    Audio,

    /// <summary>The Anthropic key.</summary>
    AnthropicKey,

    /// <summary>The store of places.</summary>
    GameData,

    /// <summary>The fixed phrases whose action has no keyboard binding.</summary>
    Phrases,

    /// <summary>Mags's notes on the player, each of which can be erased.</summary>
    Notes,

    /// <summary>Start with Windows, and the game's folder.</summary>
    General,

    /// <summary>The version, the licence, where to report a problem, and the open-source work the app uses.</summary>
    About,
}

/// <summary>
/// A section of Key Bindings (docs/app-ui.md "The Settings Window"), in the page's order, which a page
/// asked for may name, so that a tray item or the overview opens the page at it. Written as its camelCase name, in
/// <c>showPage</c> and after <see cref="Contract.SectionArgument"/>.
/// </summary>
[JsonConverter(typeof(KeySectionConverter))]
public enum KeySection
{
    /// <summary>The push-to-talk buttons, private and shared.</summary>
    PushToTalk,

    /// <summary>The voice chat's mute key, with Discord's steps, its send and its test.</summary>
    ChatMuteKey,

    /// <summary>The overlay's hotkey.</summary>
    OverlayHotkey,
}

/// <summary>A page's and a section's name, as a message and the UI's command line write them.</summary>
public static class SettingsPageNames
{
    extension(SettingsPage page)
    {
        /// <summary>The page's camelCase name, as <c>voiceFiles</c>.</summary>
        public string Name => JsonNamingPolicy.CamelCase.ConvertName(page.ToString());
    }

    extension(KeySection section)
    {
        /// <summary>The section's camelCase name, as <c>pushToTalk</c>.</summary>
        public string Name => JsonNamingPolicy.CamelCase.ConvertName(section.ToString());
    }

    /// <summary>The page named <paramref name="name"/>, matched exactly; null for none.</summary>
    public static SettingsPage? Find(string? name) =>
        Enum.GetValues<SettingsPage>().Select(page => (SettingsPage?)page).FirstOrDefault(page => page!.Value.Name == name);

    /// <summary>The section named <paramref name="name"/>, matched exactly; null for none.</summary>
    public static KeySection? FindSection(string? name) =>
        Enum.GetValues<KeySection>().Select(section => (KeySection?)section).FirstOrDefault(section => section!.Value.Name == name);
}

/// <summary>Writes a <see cref="SettingsPage"/> as its camelCase name, and reads no number.</summary>
internal sealed class SettingsPageConverter() : JsonStringEnumConverter<SettingsPage>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="KeySection"/> as its camelCase name, and reads no number.</summary>
internal sealed class KeySectionConverter() : JsonStringEnumConverter<KeySection>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
