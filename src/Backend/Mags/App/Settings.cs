using System.Text.Json.Serialization;
using Mags.Protocol;
using Mags.Voice.Buttons;

namespace Mags.App;

/// <summary>
/// The settings the player or the developer can change (docs/app-files.md "The Settings"). A setting that is not in
/// the file has its default here.
/// </summary>
internal sealed record Settings
{
    /// <summary>Whether the app starts with Windows; on until the player turns it off.</summary>
    public bool StartWithWindows { get; init; } = true;

    /// <summary>Whether debug lines are logged.</summary>
    public bool Debug { get; init; }

    /// <summary>
    /// The game's folder, as an override for when Windows refuses the process's path
    /// (<see cref="Game.GameInstall.FromSetting"/>); null for none.
    /// </summary>
    public string? GameFolder { get; init; }

    /// <summary>
    /// The private mode's push-to-talk button; null while none is picked. Internal, so that the JSON leaves the union
    /// to <see cref="PrivateButtonInFile"/>.
    /// </summary>
    internal PushToTalkButton? PrivateButton { get; init; }

    /// <summary>The private button as the file keeps it, flat, mapped once as the file is read or written.</summary>
    [JsonPropertyName("privateButton")]
    public ButtonSetting? PrivateButtonInFile
    {
        get => PrivateButton is { } button ? ButtonSetting.Of(button) : null;
        init => PrivateButton = value?.Button;
    }

    /// <summary>The shared mode's push-to-talk button, as <see cref="PrivateButton"/> is the private one's.</summary>
    internal PushToTalkButton? SharedButton { get; init; }

    /// <summary>The shared button as the file keeps it, flat, mapped once as the file is read or written.</summary>
    [JsonPropertyName("sharedButton")]
    public ButtonSetting? SharedButtonInFile
    {
        get => SharedButton is { } button ? ButtonSetting.Of(button) : null;
        init => SharedButton = value?.Button;
    }

    /// <summary>
    /// The voice chat's push-to-mute key, by the game's name for it (docs/voice-listening.md "Muting the Chat").
    /// </summary>
    public string MuteKey { get; init; } = "f13";

    /// <summary>
    /// The ID of the playback device the app speaks on, as Windows gives it, picked with <c>voice output</c>
    /// (docs/voice-speaking.md "Where the App Speaks"); null for Windows' default, and then not written, so that a file
    /// from before the setting writes back unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PlaybackDevice { get; init; }

    /// <summary>
    /// The ID of the microphone push-to-talk opens, as Windows gives it, picked on the Audio page
    /// (docs/voice-listening.md "The Audio"); null for Windows' communications default, and then not written.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Microphone { get; init; }

    /// <summary>
    /// Whether the callouts play (docs/voice-callouts.md "Silencing"); on until the player switches them off.
    /// </summary>
    public bool Callouts { get; init; } = true;

    /// <summary>
    /// Whether the debriefs are given unasked (docs/voice-callouts.md "Silencing"); on until the player switches them
    /// off.
    /// </summary>
    public bool Debriefs { get; init; } = true;

    /// <summary>
    /// Whether Mags may make a remark at a moment (docs/voice-callouts.md "When He Never Speaks"); on until the player
    /// switches them off.
    /// </summary>
    public bool Remarks { get; init; } = true;

    /// <summary>
    /// The update feed, a folder's full path or an HTTPS address (docs/app-install.md "Updates"); null for none, the
    /// default, when the app never looks for an update, and then not written.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UpdateFeed { get; init; }

    /// <summary>
    /// Whether the player has seen the first start's settings window (docs/app-pipe.md "The Settings"): written once
    /// the window opened while it was not seen closes, so that the app opens it by itself at each start until then and
    /// never after. False, the default, is not written, so that a file from before the setting writes back unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SetupSeen { get; init; }

    /// <summary>
    /// The overlay's hotkey (ADR 0052), written only once the app has registered it; null, the
    /// default, for none, and then not written, so that a file from before the setting writes back unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Hotkey? OverlayHotkey { get; init; }

    /// <summary>
    /// Whether the overlay's switch is on (docs/overlay.md "The Switch"): the UI follows the game and the hotkey is
    /// registered only then. False, the default, is not written, so that nothing is drawn over the game until the
    /// player asks for it, and a file from before the setting writes back unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Overlay { get; init; }

    /// <summary>
    /// Whether the silent mode is on (docs/voice.md "The Silent Mode"): nothing plays, and what voice would say is shown
    /// in the overlay. False, the default, is not written, so that a file from before the setting writes back unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SilentMode { get; init; }

    /// <summary>
    /// The overlay panels the player moved or switched off (docs/overlay.md "Placing a Panel"), one entry for each. Null,
    /// the default, for none, so that nothing is written until the player changes a panel and a later build can move a
    /// default. Internal, so that the JSON leaves the entries to <see cref="OverlayPanelsInFile"/>; read as the file
    /// stands, so that <see cref="App.OverlayPanels.Kept"/> keeps the valid entries alone.
    /// </summary>
    internal IReadOnlyList<PanelEntry>? OverlayPanels { get; init; }

    /// <summary>
    /// The entries as the file keeps them, mapped once as the file is read or written; one naming a panel or a corner
    /// this build doesn't know is dropped as it is read (<see cref="PanelSetting"/>). Not written while there are none.
    /// </summary>
    [JsonPropertyName("overlayPanels")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<PanelSetting>? OverlayPanelsInFile
    {
        get => OverlayPanels is { } entries ? [.. entries.Select(PanelSetting.Of)] : null;
        init => OverlayPanels = value is null ? null : [.. value.Select(setting => setting?.Entry).OfType<PanelEntry>()];
    }

    /// <summary>The push-to-talk buttons picked.</summary>
    internal PushToTalkButtons Buttons => new(PrivateButton, SharedButton);

    /// <summary>The settings with <paramref name="button"/> as the mode's button; null forgets it.</summary>
    internal Settings WithButton(PushToTalkMode mode, PushToTalkButton? button) =>
        mode == PushToTalkMode.Private ? this with { PrivateButton = button } : this with { SharedButton = button };

    /// <summary>The mode's button; null while none is picked.</summary>
    internal PushToTalkButton? Button(PushToTalkMode mode) => mode == PushToTalkMode.Private ? PrivateButton : SharedButton;
}

/// <summary>
/// The settings' JSON, generated at build time so that no reflection is needed under NativeAOT.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
