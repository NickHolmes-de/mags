using System.ComponentModel;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Audio (docs/voice-listening.md "The Audio", docs/voice-speaking.md "The Clips" and "Where the App
/// Speaks"): the microphone push-to-talk opens and the playback device the app plays on, each picked from the connected
/// devices the app sent, or Windows' default; whether every clip is in place, from the app's setup state; the
/// Callouts, Debriefs and Remarks switches, kept in step with the tray's through the app; and the Silent Mode switch
/// with its note (docs/voice.md "The Silent Mode"). The page shows what the app answers, never what was asked.
/// </summary>
internal sealed class AudioModel : PageModel, INotifyPropertyChanged
{
    private bool? _clipsMade;

    /// <param name="settings">The settings' state the switches show and change.</param>
    public AudioModel(StatusModel settings)
        : base(SettingsPage.Audio)
    {
        Settings = settings;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The microphone push-to-talk opens.</summary>
    public DevicePicker Microphone { get; } = new(
        "Windows' microphones can't be listed, so the microphone can't be changed here.",
        "The microphone picked is not connected, so push-to-talk listens on Windows' default until it is back.");

    /// <summary>The playback device the clips play on.</summary>
    public DevicePicker Playback { get; } = new(
        "Windows' playback devices can't be listed, so the device can't be changed here.",
        "The device picked is not connected, so Mags plays on Windows' default until it is back.");

    /// <summary>The settings' state the switches show and change.</summary>
    public StatusModel Settings { get; }

    /// <summary>Whether every clip is in place, as the app's setup state last said; empty while it is not known.</summary>
    public string ClipsText => _clipsMade switch
    {
        true => "Every clip is in place.",
        false => "Some clips are missing or out of date, so a Windows sound stands in for them.",
        null => "",
    };

    /// <summary>Shows whether every clip is in place, from the setup state the app sent; null while it is not known.</summary>
    public void ShowSetup(AppMessage.SetupState? state)
    {
        _clipsMade = state?.Speaking;
        Raise(nameof(ClipsText));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
