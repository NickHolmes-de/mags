using Mags.Protocol;
using Mags.Tests.Voice;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class VoicePanelModelTests
{
    private readonly TimerTime _time = new();
    private readonly VoicePanelModel _model;
    private int _id;

    public VoicePanelModelTests() => _model = new VoicePanelModel(_time, work => work());

    private static VoicePanelStage.Listening Listening(ChatMuted chat = ChatMuted.Open) => new VoicePanelStage.Listening(ButtonMode.Shared, chat);

    private void Line(ConversationKind kind, string text) => _model.Add(new AppMessage.ConversationLine(++_id, kind, new TimeOnly(20, 0), text));

    [Theory]
    [InlineData(ChatMuted.Muted, "Listening · chat muted")]
    [InlineData(ChatMuted.Open, "Listening · chat open")]
    [InlineData(ChatMuted.NotMuted, "Listening · chat not muted")]
    public void Show_Listening_ShowsWhatTheChatHearsUntilTheRelease(ChatMuted chat, string text)
    {
        _model.Show(new VoicePanelStage.Listening(ButtonMode.Private, chat));

        Assert.True(_model.Showing);
        Assert.Equal(text, _model.StageText);

        _model.Show(new VoicePanelStage.Idle());
        Assert.False(_model.HasStage);
    }

    [Fact]
    public void Show_APressThatBroughtNothing_HidesAtOnce()
    {
        _model.Show(Listening());

        _model.Show(new VoicePanelStage.Idle());

        Assert.False(_model.Showing);
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Show_APress_ClearsTheLinesBefore()
    {
        Line(ConversationKind.Answer, "Twelve thousand.");

        _model.Show(Listening());

        Assert.Empty(_model.Lines);
    }

    [Fact]
    public void Add_EachKind_ShowsItCleanedWithItsMark()
    {
        Line(ConversationKind.Heard, "what's my balance");
        Line(ConversationKind.Sent, "Deploy landing gear");
        Line(ConversationKind.Callout, "Hydrogen is tight‮ for this trip.");

        Assert.Equal(
            [
                new VoicePanelLine("“what's my balance”", Heard: true),
                new VoicePanelLine("✓ Deploy landing gear", Heard: false),
                new VoicePanelLine("Hydrogen is tight? for this trip.", Heard: false),
            ],
            _model.Lines);
    }

    [Fact]
    public void Add_PastTheMost_DropsTheOldest()
    {
        for (var i = 1; i <= VoicePanelModel.MostLines + 2; i++)
        {
            Line(ConversationKind.Debrief, $"Sentence {i}.");
        }

        Assert.Equal(VoicePanelModel.MostLines, _model.Lines.Count);
        Assert.Equal("Sentence 3.", _model.Lines[0].Text);
    }

    [Fact]
    public void Show_WaitingThenTheAnswer_ShowsTheSignOnlyWhileItWaits()
    {
        _model.Show(new VoicePanelStage.WaitingForAnswer());
        Assert.True(_model.Waiting);

        _model.Show(new VoicePanelStage.Idle());
        Line(ConversationKind.Answer, "Twelve thousand.");
        _model.Show(new VoicePanelStage.Speaking());

        Assert.False(_model.Waiting);
    }

    [Fact]
    public void Waiting_StepsTheSignOnATimer_ThatEndsWithTheWait()
    {
        _model.Show(new VoicePanelStage.WaitingForAnswer());
        Assert.Equal(VoicePanelModel.SignSteps[0], _model.Sign);
        Assert.Equal([VoicePanelModel.SignStep], _time.Dues);

        _time.FireAll();
        Assert.Equal(VoicePanelModel.SignSteps[1], _model.Sign);

        _model.Show(new VoicePanelStage.Speaking());
        Assert.Equal(VoicePanelModel.SignSteps[0], _model.Sign);
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Idle_SixSecondsOn_FadesOverHalfASecondThenHides()
    {
        var shown = new List<bool>();
        _model.ShowingChanged += () => shown.Add(_model.Showing);
        Line(ConversationKind.Fixed, "Say again.");
        Assert.Equal(VoicePanelModel.Linger, _time.LastDue);

        _time.FireAll();
        Assert.True(_model.Fading);
        Assert.True(_model.Showing);
        Assert.Equal(VoicePanelModel.FadeTime, _time.LastDue);

        _time.FireAll();
        Assert.False(_model.Showing);
        Assert.Equal([true, false], shown);
        Assert.Equal(0, _time.Pending);
    }

    [Theory]
    [InlineData("listening")]
    [InlineData("waiting")]
    [InlineData("speaking")]
    public void Busy_StartsNoFade_AndANewLineShowsItClearAgain(string busy)
    {
        Line(ConversationKind.Fixed, "Say again.");
        _time.FireAll();
        Assert.True(_model.Fading);

        _model.Show(busy switch
        {
            "listening" => Listening(),
            "waiting" => new VoicePanelStage.WaitingForAnswer(),
            _ => new VoicePanelStage.Speaking(),
        });

        Assert.False(_model.Fading);
        Assert.True(_model.Showing);

        // No wait to fade runs; only the sign steps while an answer is waited on.
        Assert.Equal(busy == "waiting" ? 1 : 0, _time.Pending);
    }

    [Fact]
    public void ATimerOverOneSinceReplaced_DoesNothing()
    {
        Line(ConversationKind.Fixed, "Say again.");
        _time.FireAll();
        Line(ConversationKind.Fixed, "Cancelled.");

        // The fade's own timer was let go; only the new wait is pending.
        Assert.Equal(1, _time.Pending);
        Assert.False(_model.Fading);
    }

    [Fact]
    public void Clear_HidesAtOnceWithNothingLeft()
    {
        _model.Show(new VoicePanelStage.WaitingForAnswer());
        Line(ConversationKind.Heard, "what's my balance");

        _model.Clear();

        Assert.False(_model.Showing);
        Assert.False(_model.Waiting);
        Assert.Empty(_model.Lines);
        Assert.Equal(0, _time.Pending);
    }
}
