using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class VoiceChatModelTests
{
    private static readonly AppMessage.MuteKeys Keys = new(
        "f13",
        [
            new MuteKeyOption("f13", null, null, null),
            new MuteKeyOption("f14", MuteKeyRefusal.BoundInGame, "Flight Ready", null),
            new MuteKeyOption("f15", MuteKeyRefusal.PushToTalkButton, null, ButtonMode.Private),
            new MuteKeyOption("f16", null, null, null),
        ]);

    private readonly ActionModel _actions = new();
    private readonly VoiceChatModel _model;
    private readonly List<string> _keys = [];
    private int _sends;
    private int _tests;

    public VoiceChatModelTests()
    {
        _model = new VoiceChatModel(_actions);
        _model.KeyRequested += _keys.Add;
        _model.SendRequested += () => _sends++;
        _model.TestRequested += () => _tests++;
        _model.Show(Keys);
    }

    [Fact]
    public void Show_TheKeys_ListsEachWithWhatMakesItUnusable()
    {
        Assert.Equal(["F13", "F14: bound in the game to Flight Ready", "F15: the private push-to-talk button", "F16"], _model.Keys.Select(k => k.Text));
        Assert.Equal("f13", _model.Selected?.Key);
        Assert.True(_model.CanAct);
    }

    [Fact]
    public void Selected_AUsableKey_AsksTheAppToKeepIt()
    {
        _model.Selected = _model.Keys[3];

        Assert.Equal(["f16"], _keys);
    }

    [Fact]
    public void Selected_AnUnusableKey_SaysWhyAndAsksNothing()
    {
        _model.Selected = _model.Keys[1];

        Assert.Empty(_keys);
        Assert.Equal("F14: bound in the game to Flight Ready, so it can't be the mute key.", _model.Note);
        Assert.Equal("f13", _model.Selected?.Key);
    }

    [Fact]
    public void Show_TheKeyInUseUnusable_SaysSoAndOffersNoAction()
    {
        _model.Show(Keys with { Current = "f14" });

        Assert.False(_model.CanAct);
        Assert.StartsWith("F14: bound in the game to Flight Ready, so a private press opens no microphone.", _model.Note, StringComparison.Ordinal);
        _model.Send.Execute(null);
        Assert.Equal(0, _sends);
    }

    [Fact]
    public void SendAndTest_AskTheAppAndSayWhatHappensWhileTheyRun()
    {
        _model.Send.Execute(null);
        _model.Test.Execute(null);
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.TestMuteKey));

        Assert.Equal((1, 1), (_sends, _tests));
        Assert.True(_model.Running);
        Assert.False(_model.CanAct);
        Assert.StartsWith("F13 is held for 5 seconds", _model.RunningText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndText_ARefusalBeforeTheKeyChanged_IsNoLongerSaid()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.SendMuteKey, ActionRefusal.MuteKeyUnusable));
        Assert.NotEmpty(_model.EndText);

        _model.Show(Keys with { Current = "f16" });

        Assert.Empty(_model.EndText);
    }

    [Fact]
    public void EndText_ACancelledTest_SaysTheKeyIsUpAgain()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.TestMuteKey));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.TestMuteKey, ActionOutcome.Cancelled));

        Assert.Equal("Cancelled: the key is up again.", _model.EndText);
    }

    [Fact]
    public void EndText_ASendWindowsRefused_SaysWhy()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.SendMuteKey));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.SendMuteKey, ActionOutcome.SendRefused));

        Assert.StartsWith("Windows refused to send the key", _model.EndText, StringComparison.Ordinal);
    }
}
