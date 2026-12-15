using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Audio (docs/voice-listening.md "The Audio", docs/voice.md "Shown in Place of Speech"): the microphone push-to-talk
/// opens, picked from the connected devices the app sent, or Windows' default; the Callouts, Debriefs and Remarks
/// switches, kept in step with the tray's through the app; and a note while the overlay, which alone shows what Mags
/// says, is off. The page shows what the app answers, never what was asked.
/// </summary>
internal sealed class AudioModel : PageModel
{
    /// <param name="settings">The settings' state the switches show and change.</param>
    public AudioModel(StatusModel settings)
        : base(SettingsPage.Audio)
    {
        Settings = settings;
    }

    /// <summary>The microphone push-to-talk opens.</summary>
    public DevicePicker Microphone { get; } = new(
        "Windows' microphones can't be listed, so the microphone can't be changed here.",
        "The microphone picked is not connected, so push-to-talk listens on Windows' default until it is back.");

    /// <summary>The settings' state the switches show and change.</summary>
    public StatusModel Settings { get; }
}
