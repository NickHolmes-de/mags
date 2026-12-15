using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class AudioModelTests
{
    private static readonly DeviceOption[] TwoMicrophones =
        [new DeviceOption("{headset}", "Headset", IsDefault: true), new DeviceOption("{desk}", "Desk microphone", IsDefault: false)];

    private readonly StatusModel _settings = new();
    private readonly AudioModel _model;
    private readonly List<string?> _microphoneRequested = [];

    public AudioModelTests()
    {
        _model = new AudioModel(_settings);
        _model.Microphone.Requested += _microphoneRequested.Add;
    }

    [Fact]
    public void Title_IsAudio() => Assert.Equal("Audio", _model.Title);

    [Fact]
    public void Show_ListsWindowsDefaultFirstThenEachDeviceWithTheDefaultMarked()
    {
        _model.Microphone.Show(TwoMicrophones, null);

        Assert.True(_model.Microphone.Known);
        Assert.Equal(
            [new DeviceChoice(null, DevicePicker.WindowsDefault), new DeviceChoice("{headset}", "Headset (Windows' default)"), new DeviceChoice("{desk}", "Desk microphone")],
            _model.Microphone.Devices);
        Assert.Equal(new DeviceChoice(null, DevicePicker.WindowsDefault), _model.Microphone.Selected);
        Assert.Equal("", _model.Microphone.Note);
    }

    [Fact]
    public void Selected_AnotherDevice_AsksTheAppAndShowsWhatItAnswers()
    {
        _model.Microphone.Show(TwoMicrophones, null);

        _model.Microphone.Selected = new DeviceChoice("{desk}", "Desk microphone");

        Assert.Equal(["{desk}"], _microphoneRequested);
        Assert.Equal(DevicePicker.WindowsDefault, _model.Microphone.Selected?.Text);

        _model.Microphone.Show(TwoMicrophones, "{desk}");

        Assert.Equal("{desk}", _model.Microphone.Selected?.Id);

        _model.Microphone.Selected = new DeviceChoice(null, DevicePicker.WindowsDefault);

        Assert.Equal(["{desk}", null], _microphoneRequested);
    }

    [Fact]
    public void Selected_TheDeviceHeld_AsksNothing()
    {
        _model.Microphone.Show(TwoMicrophones, "{desk}");

        _model.Microphone.Selected = new DeviceChoice("{desk}", "Desk microphone");

        Assert.Empty(_microphoneRequested);
    }

    [Fact]
    public void Show_NotListed_DisablesTheListAndSaysWhy()
    {
        _model.Microphone.Show(null, null);

        Assert.False(_model.Microphone.Known);
        Assert.Empty(_model.Microphone.Devices);
        Assert.Contains("can't be listed", _model.Microphone.Note, StringComparison.Ordinal);

        _model.Microphone.Selected = new DeviceChoice("{desk}", "Desk microphone");

        Assert.Empty(_microphoneRequested);
    }

    [Fact]
    public void Clear_WaitsForTheApp()
    {
        _model.Microphone.Show(TwoMicrophones, null);

        _model.Microphone.Clear();

        Assert.False(_model.Microphone.Known);
        Assert.Null(_model.Microphone.Selected);
        Assert.Equal("", _model.Microphone.Note);
    }

    [Fact]
    public void Microphone_Selected_AsksTheAppForTheMicrophoneAloneAndShowsWhatItAnswers()
    {
        _model.Microphone.Show(TwoMicrophones, null);

        _model.Microphone.Selected = new DeviceChoice("{desk}", "Desk microphone");

        Assert.Equal(["{desk}"], _microphoneRequested);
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
    public void OverlayNote_ShowsOnceKnownWhileTheOverlayIsOff()
    {
        Assert.Equal("", _settings.OverlayNote);

        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: true));

        Assert.Equal("", _settings.OverlayNote);

        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false));

        Assert.Equal(StatusModel.OverlayOffNote, _settings.OverlayNote);

        _settings.Forget();

        Assert.Equal("", _settings.OverlayNote);
    }
}
