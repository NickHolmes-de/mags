using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class AudioModelTests
{
    private static readonly DeviceOption[] TwoDevices =
        [new DeviceOption("{speakers}", "Speakers", IsDefault: true), new DeviceOption("{mixer}", "Mixer input", IsDefault: false)];

    private static readonly DeviceOption[] TwoMicrophones =
        [new DeviceOption("{headset}", "Headset", IsDefault: true), new DeviceOption("{desk}", "Desk microphone", IsDefault: false)];

    private readonly StatusModel _settings = new();
    private readonly ActionModel _actions = new();
    private readonly AudioModel _model;
    private readonly List<string?> _requested = [];
    private readonly List<string?> _microphoneRequested = [];
    private readonly List<string> _asked = [];

    public AudioModelTests()
    {
        _model = new AudioModel(_settings, _actions);
        _model.Playback.Requested += _requested.Add;
        _model.Microphone.Requested += _microphoneRequested.Add;
        _model.MakeClipsRequested += () => _asked.Add("makeClips");
        _model.TestSpeechRequested += () => _asked.Add("testSpeech");
    }

    [Fact]
    public void MakeClips_NothingRuns_AsksTheAppAndShowsTheShareWhileTheyAreMade()
    {
        _model.MakeClips.Execute(null);

        Assert.Equal(["makeClips"], _asked);

        _actions.Show(new AppMessage.ActionStarted(4, ActionKind.MakeClips));
        _actions.Show(new AppMessage.ActionProgress(4, new ActionStep.Share(0.25)));

        Assert.True(_model.MakingClips);
        Assert.False(_model.CanAct);
        Assert.Equal(25, _model.Percent);

        // Nothing else starts while one runs.
        _model.TestSpeech.Execute(null);

        Assert.Equal(["makeClips"], _asked);

        _actions.Show(new AppMessage.ActionEnded(4, ActionKind.MakeClips, ActionOutcome.Cancelled));

        Assert.False(_model.MakingClips);
        Assert.StartsWith("Stopped", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void TestSpeech_Ended_SaysHow()
    {
        _model.TestSpeech.Execute(null);
        _actions.Show(new AppMessage.ActionStarted(5, ActionKind.TestSpeech));

        Assert.True(_model.TestingSpeech);

        _actions.Show(new AppMessage.ActionEnded(5, ActionKind.TestSpeech, ActionOutcome.Done));

        Assert.Equal(["testSpeech"], _asked);
        Assert.StartsWith("That was the test speech", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndText_RefusedWithNoVoice_SaysWhereToGetIt()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.TestSpeech, ActionRefusal.VoiceNotLoaded));

        Assert.Contains("Voice Files", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void ClipsText_FollowsTheSetupState()
    {
        Assert.Equal("", _model.ClipsText);

        _model.ShowSetup(new AppMessage.SetupState(Seen: true, GameTelemetry: true, VoiceFiles: true, PushToTalk: true, Speaking: false, AnthropicKey: true, GameData: true, Overlay: false));

        Assert.StartsWith("Some clips are missing", _model.ClipsText, StringComparison.Ordinal);

        _model.ShowSetup(new AppMessage.SetupState(Seen: true, GameTelemetry: true, VoiceFiles: true, PushToTalk: true, Speaking: true, AnthropicKey: true, GameData: true, Overlay: false));

        Assert.Equal("Every clip is made.", _model.ClipsText);
    }

    [Fact]
    public void Title_IsAudio() => Assert.Equal("Audio", _model.Title);

    [Fact]
    public void Show_ListsWindowsDefaultFirstThenEachDeviceWithTheDefaultMarked()
    {
        _model.Playback.Show(TwoDevices, null);

        Assert.True(_model.Playback.Known);
        Assert.Equal(
            [new DeviceChoice(null, DevicePicker.WindowsDefault), new DeviceChoice("{speakers}", "Speakers (Windows' default)"), new DeviceChoice("{mixer}", "Mixer input")],
            _model.Playback.Devices);
        Assert.Equal(new DeviceChoice(null, DevicePicker.WindowsDefault), _model.Playback.Selected);
        Assert.Equal("", _model.Playback.Note);
    }

    [Fact]
    public void Selected_AnotherDevice_AsksTheAppAndShowsWhatItAnswers()
    {
        _model.Playback.Show(TwoDevices, null);

        _model.Playback.Selected = new DeviceChoice("{mixer}", "Mixer input");

        Assert.Equal(["{mixer}"], _requested);
        Assert.Equal(DevicePicker.WindowsDefault, _model.Playback.Selected?.Text);

        _model.Playback.Show(TwoDevices, "{mixer}");

        Assert.Equal("{mixer}", _model.Playback.Selected?.Id);

        _model.Playback.Selected = new DeviceChoice(null, DevicePicker.WindowsDefault);

        Assert.Equal(["{mixer}", null], _requested);
    }

    [Fact]
    public void Selected_TheDeviceHeld_AsksNothing()
    {
        _model.Playback.Show(TwoDevices, "{mixer}");

        _model.Playback.Selected = new DeviceChoice("{mixer}", "Mixer input");

        Assert.Empty(_requested);
    }

    [Fact]
    public void Show_ThePickedOneMissing_SelectsNoneAndSaysWindowsDefaultPlays()
    {
        _model.Playback.Show(TwoDevices, "{unplugged}");

        Assert.Null(_model.Playback.Selected);
        Assert.Contains("Mags speaks on Windows' default", _model.Playback.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_NotListed_DisablesTheListAndSaysWhy()
    {
        _model.Playback.Show(null, null);

        Assert.False(_model.Playback.Known);
        Assert.Empty(_model.Playback.Devices);
        Assert.Contains("can't be listed", _model.Playback.Note, StringComparison.Ordinal);

        _model.Playback.Selected = new DeviceChoice("{mixer}", "Mixer input");

        Assert.Empty(_requested);
    }

    [Fact]
    public void Clear_WaitsForTheApp()
    {
        _model.Playback.Show(TwoDevices, null);

        _model.Playback.Clear();

        Assert.False(_model.Playback.Known);
        Assert.Null(_model.Playback.Selected);
        Assert.Equal("", _model.Playback.Note);
    }

    [Fact]
    public void Microphone_Selected_AsksTheAppForTheMicrophoneAloneAndShowsWhatItAnswers()
    {
        _model.Microphone.Show(TwoMicrophones, null);

        _model.Microphone.Selected = new DeviceChoice("{desk}", "Desk microphone");

        Assert.Equal(["{desk}"], _microphoneRequested);
        Assert.Empty(_requested);
        Assert.Null(_model.Microphone.Selected?.Id);

        _model.Microphone.Show(TwoMicrophones, "{desk}");

        Assert.Equal("{desk}", _model.Microphone.Selected?.Id);
    }

    [Fact]
    public void Microphone_ThePickedOneMissing_SaysPushToTalkListensOnWindowsDefault()
    {
        _model.Microphone.Show(TwoMicrophones, "{unplugged}");

        Assert.Null(_model.Microphone.Selected);
        Assert.Contains("push-to-talk listens on Windows' default", _model.Microphone.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void DebriefsOn_Flipped_AsksTheAppAndFollowsTheSettingsItSends()
    {
        var asked = new List<bool>();
        _settings.DebriefsRequested += asked.Add;
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));

        _settings.DebriefsOn = false;

        Assert.Equal([false], asked);

        // The tray switched them back on: the switch follows, and asks nothing.
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));

        Assert.True(_settings.DebriefsOn);
        Assert.Equal([false], asked);
    }

    [Fact]
    public void RemarksOn_Flipped_AsksTheAppAndFollowsTheSettingsItSends()
    {
        var asked = new List<bool>();
        _settings.RemarksRequested += asked.Add;
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false, Remarks: true));
        Assert.True(_settings.RemarksOn);

        _settings.RemarksOn = false;

        Assert.Equal([false], asked);

        // The tray switched them back on: the switch follows, and asks nothing.
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false, Remarks: true));

        Assert.True(_settings.RemarksOn);
        Assert.Equal([false], asked);
    }

    [Fact]
    public void SilentMode_Flipped_AsksTheApp_AndItsNoteFollowsTheOverlayAndTheVoiceHeld()
    {
        var asked = new List<bool>();
        _settings.SilentModeRequested += asked.Add;
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: true));
        Assert.Equal("", _settings.SilentModeNote);

        _settings.SilentMode = true;

        Assert.Equal([true], asked);
        Assert.Equal("", _settings.SilentModeNote);

        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false, SilentMode: true, VoiceHeld: true));

        Assert.Equal($"{StatusModel.OverlayOffNote} {StatusModel.VoiceHeldNote}", _settings.SilentModeNote);
        Assert.Equal([true], asked);
    }

    [Fact]
    public void TestSpeech_RefusedInTheSilentMode_SaysWhy()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.TestSpeech, ActionRefusal.SilentMode));

        Assert.StartsWith("The silent mode is on", _model.EndText, StringComparison.Ordinal);
    }
}
