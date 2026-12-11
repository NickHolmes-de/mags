using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Audio (docs/voice-listening.md "The Audio", docs/voice-speaking.md "The Clips" and "Where the App
/// Speaks"): the microphone push-to-talk opens and the playback device the app speaks on, each picked from the connected
/// devices the app sent, or Windows' default; "Make clips", with the share made and "Cancel" while they are made, and
/// "Test speech", with "Cancel" while it plays, each run by the app with the speaking voice it holds; whether every clip
/// is made, from the app's setup state; the Callouts, Debriefs and Remarks switches, kept in step with the tray's through the
/// app; and the Silent Mode switch with its note (docs/voice.md "The Silent Mode"). The page shows what the app answers,
/// never what was asked.
/// </summary>
internal sealed class AudioModel : PageModel, INotifyPropertyChanged
{
    private bool? _clipsMade;

    /// <param name="settings">The settings' state the switches show and change.</param>
    /// <param name="actions">The action running, which disables the page's actions and carries their progress and end.</param>
    public AudioModel(StatusModel settings, ActionModel actions)
        : base(SettingsPage.Audio)
    {
        Settings = settings;
        Actions = actions;
        MakeClips = new RelayCommand(() => Start(MakeClipsRequested));
        TestSpeech = new RelayCommand(() => Start(TestSpeechRequested));
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    Raise(nameof(CanAct));
                    Raise(nameof(MakingClips));
                    Raise(nameof(TestingSpeech));
                    break;
                case nameof(ActionModel.Share):
                    Raise(nameof(Percent));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    Raise(nameof(EndText));
                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The microphone push-to-talk opens.</summary>
    public DevicePicker Microphone { get; } = new(
        "Windows' microphones can't be listed, so the microphone can't be changed here.",
        "The microphone picked is not connected, so push-to-talk listens on Windows' default until it is back.");

    /// <summary>The playback device the clips and the speaking voice play on.</summary>
    public DevicePicker Playback { get; } = new(
        "Windows' playback devices can't be listed, so the device can't be changed here.",
        "The device picked is not connected, so Mags speaks on Windows' default until it is back.");

    /// <summary>Raised when the player asks the app to make the clips.</summary>
    public event Action? MakeClipsRequested;

    /// <summary>Raised when the player asks the app for the test speech.</summary>
    public event Action? TestSpeechRequested;

    /// <summary>The settings' state the switches show and change.</summary>
    public StatusModel Settings { get; }

    /// <summary>The action running, whose "Cancel" the page shows while the clips are made or the test speech plays.</summary>
    public ActionModel Actions { get; }

    public ICommand MakeClips { get; }

    public ICommand TestSpeech { get; }

    /// <summary>Whether "Make clips" and "Test speech" can be pressed: no action runs.</summary>
    public bool CanAct => Actions.CanStart;

    /// <summary>Whether the clips are being made.</summary>
    public bool MakingClips => Actions.Running == ActionKind.MakeClips;

    /// <summary>Whether the test speech plays.</summary>
    public bool TestingSpeech => Actions.Running == ActionKind.TestSpeech;

    /// <summary>The share of the clips made, from 0 to 100.</summary>
    public double Percent => (Actions.Share ?? 0) * 100;

    /// <summary>Whether every clip is made, as the app's setup state last said; empty while it is not known.</summary>
    public string ClipsText => _clipsMade switch
    {
        true => "Every clip is made.",
        false => "Some clips are missing or out of date, so a Windows sound stands in for them. Make them here.",
        null => "",
    };

    /// <summary>How the last clips or test speech ended, or why they did not start; empty when there is nothing to say.</summary>
    public string EndText => (Actions.LastEnded, Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.MakeClips or ActionKind.TestSpeech, Reason: ActionRefusal.VoiceNotLoaded }) =>
            "The speaking voice is not loaded. Download it on Voice Files, or wait while it loads, then try again.",
        (_, { Kind: ActionKind.TestSpeech, Reason: ActionRefusal.SilentMode }) =>
            "The silent mode is on, so Mags says nothing aloud. Switch it off below to hear the test speech.",
        (_, { Kind: ActionKind.MakeClips, Reason: ActionRefusal.SilentMode }) =>
            "The silent mode loads no speaking voice to make the clips with. Switch it off below, then make them.",
        (_, { Kind: ActionKind.MakeClips or ActionKind.TestSpeech }) => "Something else is running. Try once it ends.",
        ({ Kind: ActionKind.MakeClips, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "The clips are made.",
            ActionOutcome.Cancelled => "Stopped: the clips made so far are kept, and the rest are still missing.",
            _ => "The clips could not all be made. The app's log says more.",
        },
        ({ Kind: ActionKind.TestSpeech, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "That was the test speech: a clip, then a made-up answer in the speaking voice.",
            ActionOutcome.Cancelled => "The test speech was stopped.",
            _ => "The test speech failed. The app's log says more.",
        },
        _ => "",
    };

    /// <summary>Shows whether every clip is made, from the setup state the app sent; null while it is not known.</summary>
    public void ShowSetup(AppMessage.SetupState? state)
    {
        _clipsMade = state?.Speaking;
        Raise(nameof(ClipsText));
    }

    private void Start(Action? requested)
    {
        if (CanAct)
        {
            requested?.Invoke();
        }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
