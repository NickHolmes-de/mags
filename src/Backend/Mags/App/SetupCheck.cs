using Mags.Keys;
using Mags.Protocol;
using Mags.Voice.Recognition;

namespace Mags.App;

/// <summary>
/// Works the setup's state out from what is in place, never from a flag (docs/app-pipe.md "The Settings"), for
/// the settings window's overview: the voice's model files in the app's folder, the push-to-talk buttons picked, a key
/// set, as <c>key status</c> says it, without reading it, the store of places' state, and the overlay's hotkey, which the
/// settings hold only once it is registered. Each check reads the disk, so it is made only for a connected UI.
/// </summary>
/// <param name="folder">The app's folder, which holds the speech model.</param>
/// <param name="keys">Where the API keys are kept; asked only whether one is.</param>
internal sealed class SetupCheck(string folder, IKeyStore keys)
{
    /// <summary>The setup's state now.</summary>
    /// <param name="settings">The settings as the app holds them.</param>
    /// <param name="placesDone">Whether the store of places is there and matches the game's build, as far as it is known.</param>
    /// <param name="telemetryDone">Whether telemetry's setup check finds nothing missing, the actions' line included.</param>
    public AppMessage.SetupState State(Settings settings, bool placesDone, bool telemetryDone) => new(
        Seen: settings.SetupSeen,
        GameTelemetry: telemetryDone,
        VoiceFiles: VoiceFilesInPlace(),
        PushToTalk: settings.PrivateButton is not null || settings.SharedButton is not null,
        AnthropicKey: KeySet(),
        GameData: placesDone,
        Overlay: settings.OverlayHotkey is not null);

    /// <summary>
    /// Whether the file the downloads place is there: the speech model. Its pin is checked as voice loads, not here, so
    /// that the check reads no file whole.
    /// </summary>
    private bool VoiceFilesInPlace() => File.Exists(Path.Combine(folder, SpeechFiles.Model.Name));

    /// <summary>Whether the Anthropic key is set; a store Windows refuses counts as none.</summary>
    private bool KeySet()
    {
        try
        {
            return keys.Has(ApiKeys.Anthropic);
        }
        catch (KeyStoreException)
        {
            return false;
        }
    }
}
