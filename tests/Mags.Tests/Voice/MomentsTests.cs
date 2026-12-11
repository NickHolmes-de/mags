using System.Text.RegularExpressions;
using Mags.Logging;
using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

/// <summary>A moment's exchange (docs/voice-callouts.md "The Exchange"): a remark or silence, and nothing else.</summary>
public sealed class MomentsTests : IDisposable
{
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly FakeGameReadings _readings = new();
    private readonly TimerTime _time = new();
    /// <summary>What was said, by its case of <see cref="Saying"/>.</summary>
    private readonly List<object> _said = [];
    private readonly List<TranscriptLine> _transcript = [];
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly LlmSender _sender;
    private readonly ExchangeBudget _budget;
    private readonly FollowUps _followUps;
    private readonly Answers _answers;
    private readonly Moments _moments;

    public MomentsTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _sender = new LlmSender(_llm, _keys, _time, _log);
        _budget = new ExchangeBudget(TimeProvider.System);
        _followUps = new FollowUps(_time);
        _answers = new Answers(_sender, _readings, _budget, s => _said.Add(s.Value!), (_, _) => { }, _time, _log, followUps: _followUps);
        _moments = new Moments(_sender, _answers, _budget, Hear, _time, _log, _followUps, _transcript.Add);
    }

    /// <summary>Whether the made-up speaker starts a remark it is given, as the player hearing it.</summary>
    private bool Heard { get; set; } = true;

    private void Hear(Saying saying)
    {
        _said.Add(saying.Value!);
        if (Heard && saying.Value is TextSaying text)
        {
            text.Begun?.Invoke();
        }
    }

    public void Dispose()
    {
        _followUps.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task Open_ARemark_IsQueuedAsARemark_WithTheExchangesToken()
    {
        using var exchange = new CancellationTokenSource();
        _llm.Answer("Home again. Kettle's on, Captain.");

        var outcome = await _moments.OpenAsync(Moment.BackInPort, exchange: exchange.Token);

        Assert.Equal(MomentOutcome.Spoken, outcome);
        var remark = Assert.IsType<TextSaying>(Assert.Single(_said));
        Assert.Equal(("Home again. Kettle's on, Captain.", SpeechPriority.Remark, exchange.Token), (remark.Text, remark.Priority, remark.Exchange));
        Assert.Contains(Moments.OpenedLine, Log(), StringComparison.Ordinal);
        Assert.Contains(Moments.SpokenLine, Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("Kettle", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("Moment:", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_SendsOneRequest_WithNoTools_TheAnswersModel_AndItsOwnPrompt()
    {
        _llm.Answer("[quiet]");

        await _moments.OpenAsync(Moment.FightOver, exchange: TestContext.Current.CancellationToken);

        var request = Assert.Single(_llm.Requests);
        Assert.Empty(request.Tools);
        Assert.Equal((LlmModels.Exchange, Moments.MaxTokens, LlmThinking.Off, false), (request.Model, request.MaxTokens, request.Thinking, request.ToolChoiceNone));
        Assert.Equal(Moments.SystemPrompt, request.System);
        Assert.StartsWith(Answers.Persona, request.System, StringComparison.Ordinal);
        Assert.Contains(Answers.BriefingSentence, request.System, StringComparison.Ordinal);
        Assert.EndsWith(Moments.SituationSentence, request.System, StringComparison.Ordinal);
        Assert.DoesNotContain(Answers.SituationSentence, request.System, StringComparison.Ordinal);
        Assert.DoesNotContain("five sentences", request.System, StringComparison.Ordinal);
        Assert.Contains("write [quiet] alone", request.System, StringComparison.Ordinal);
        Assert.DoesNotContain("game", request.System[Answers.Persona.Length..], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Open_TheFirstMessage_IsTheDate_TheBriefing_AndTheMomentsLine()
    {
        _readings.Situation = Situation.InPort;
        _llm.Answer("[quiet]");

        await _moments.OpenAsync(Moment.LongQuiet, exchange: TestContext.Current.CancellationToken);

        var opening = Assert.IsType<TextBlock>(Assert.Single(Assert.Single(Assert.Single(_llm.Requests).Messages).Content).Value).Text;
        Assert.Matches(@"^Today is \d{4}-\d{2}-\d{2}, in the month \d{4}-\d{2}\. Now: in port\. Moment: a long quiet in port\. Up to three sentences, never more, or \[quiet\]\.$", opening);
        Assert.DoesNotContain("The player said", opening, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Moment.PlaceOfLoss, "Moment: landed where a ship was lost before. One sentence and never a second, or [quiet].", 2)]
    [InlineData(Moment.CloseCall, "Moment: a close call on fuel, now past. One sentence and never a second, or [quiet].", 2)]
    [InlineData(Moment.FightOver, "Moment: a fight just ended. One sentence and never a second, or [quiet].", 2)]
    [InlineData(Moment.BackInPort, "Moment: back in port. One sentence and never a second, or [quiet].", 2)]
    [InlineData(Moment.LongQuiet, "Moment: a long quiet in port. Up to three sentences, never more, or [quiet].", 4)]
    [InlineData(Moment.SessionStart, "Moment: the start of a session. One sentence and never a second, or [quiet].", 2)]
    public async Task Open_EachMoment_SendsOnlyItsFixedLine_FromTheAllowListsEnum(Moment moment, string line, int sentences)
    {
        _llm.Answer("[quiet]");

        await _moments.OpenAsync(moment, exchange: TestContext.Current.CancellationToken);

        Assert.Equal(line, LlmAllowList.Moment(moment));
        Assert.Equal(sentences, MomentTable.Rows[moment].Sentences);
        Assert.EndsWith(" " + line, Assert.IsType<TextBlock>(_llm.Requests[0].Messages[0].Content[0].Value).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void MomentTable_HasARowForEveryMoment_AndNoLineWithADigit()
    {
        Assert.Equal(Enum.GetValues<Moment>().Order(), MomentTable.Rows.Keys.Order());
        Assert.All(MomentTable.Rows.Values, row => Assert.DoesNotMatch(@"\d", row.Sent));
    }

    [Theory]
    [InlineData("[quiet]", MomentOutcome.Quiet, "[quiet]")]
    [InlineData("Mags: [QUIET]", MomentOutcome.Quiet, "[quiet]")]
    [InlineData("Not worth a word. [Quiet]", MomentOutcome.Quiet, "[quiet]")]
    [InlineData("", MomentOutcome.NoText, "no text")]
    [InlineData("Mags here.", MomentOutcome.NoText, "no text")]
    [InlineData("No query is needed here, so I'll say nothing.", MomentOutcome.NoText, "no text")]
    [InlineData("Home. Kettle's on. Bevvy after.", MomentOutcome.TooLong, "too long")]
    public async Task Open_Silence_SaysNothing_AndLogsWhy(string answer, MomentOutcome expected, string why)
    {
        _llm.Answer(answer);

        var outcome = await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);

        Assert.Equal(expected, outcome);
        Assert.Empty(_said);
        Assert.Contains($"{Moments.SilenceLine}: {why}", Log(), StringComparison.Ordinal);
        Assert.Null(_followUps.LastAnswer());
    }

    [Fact]
    public async Task Open_ALongQuiet_TakesUpToFourSentences()
    {
        _llm.Answer("Quiet one. We was in Pyro once. Never mind. Pour us a bevvy.");

        Assert.Equal(MomentOutcome.Spoken, await _moments.OpenAsync(Moment.LongQuiet, exchange: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Open_ALabelAndReasoning_AreTakenOff_AndTheRestSpoken()
    {
        _llm.Answer("This needs no query. Mags: Home again.");

        await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);

        Assert.Equal("Home again.", Assert.IsType<TextSaying>(Assert.Single(_said)).Text);
        Assert.Contains(Answers.ReasoningLine, Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_AMarkedRemark_SpeaksOnlyWhatTheMarkerHolds_AndLogsTheRestHeldBack_WithNoWordOfIt()
    {
        _llm.Answer("Just one sentence, the crew mate's line here. <say>Home again, la</say>");

        Assert.Equal(MomentOutcome.Spoken, await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken));

        Assert.Equal("Home again, la.", Assert.IsType<TextSaying>(Assert.Single(_said)).Text);
        Assert.Contains(Answers.OutsideLine, Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("crew mate", Log(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<say>[quiet]</say>")]
    [InlineData("Nothing to say. [quiet] <say>Home again.</say>")]
    public async Task Open_QuietInsideOrOutsideAMarker_IsSilence(string answer)
    {
        _llm.Answer(answer);

        Assert.Equal(MomentOutcome.Quiet, await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken));
        Assert.Empty(_said);
    }

    [Fact]
    public async Task Open_AnUnmarkedRemark_IsSpokenAsWritten_AndLoggedAsHavingNoMarker()
    {
        _llm.Answer("Home again.");

        Assert.Equal(MomentOutcome.Spoken, await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken));
        Assert.Contains(Answers.NoMarkerLine, Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Said_SeveralMarkers_EachCloseEndsASentence_AndTheLengthCountsThem()
    {
        var said = Moments.Said("<say>Home again</say> plan <say>Kettle's on</say><say>Bevvy after.", out var heldBack);

        Assert.Equal(["Home again", "Kettle's on", "Bevvy after."], said);
        Assert.Empty(heldBack);
    }

    [Fact]
    public void Said_ALaterSentenceOfReasoning_IsTakenOff_ButNotOneNamingThePlayer()
    {
        var said = Moments.Said("Home again. No query needed for that. The player's earned a bevvy.", out var heldBack);

        Assert.Equal(["Home again.", "The player's earned a bevvy."], said);
        Assert.Equal(["No query needed for that."], heldBack);
    }

    [Fact]
    public void Said_AfterThreeSentencesHeldAtTheOpening_SpeaksARemarkWithNoWordToThePlayer()
    {
        var said = Moments.Said("The player is back. No query needed. I'll keep it in character. Home again. Kettle's on.", out var heldBack);

        Assert.Equal(["Home again.", "Kettle's on."], said);
        Assert.Equal(["The player is back.", "No query needed.", "I'll keep it in character."], heldBack);
    }

    [Fact]
    public void Said_AnOpeningWithNothingToSayOnceItsLabelIsOff_LeavesTheOpeningToTheNext()
    {
        var said = Moments.Said("Mags: ... No query needed for this. Home again.", out var heldBack);

        Assert.Equal(["Home again."], said);
        Assert.Equal(["No query needed for this."], heldBack);
    }

    [Fact]
    public async Task Open_ARequestThatFails_IsSilence_WithNoClip()
    {
        _llm.Fail(LlmFailure.Failed, 529);

        Assert.Equal(MomentOutcome.RequestFailed, await _moments.OpenAsync(Moment.SessionStart, exchange: TestContext.Current.CancellationToken));

        Assert.Empty(_said);
        Assert.Contains($"{Moments.SilenceLine}: failed", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_AnUnexpectedException_IsSilence_LoggedByItsType()
    {
        _llm.Responses.Enqueue((_, _, _) => throw new FormatException("MARKER"));

        Assert.Equal(MomentOutcome.Failed, await _moments.OpenAsync(Moment.SessionStart, exchange: TestContext.Current.CancellationToken));

        Assert.Empty(_said);
        Assert.Contains("A moment's exchange failed: FormatException", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_WithNoKey_MakesNoRequest()
    {
        _keys.Keys.Clear();

        Assert.Equal(MomentOutcome.NoKey, await _moments.OpenAsync(Moment.SessionStart, exchange: TestContext.Current.CancellationToken));

        Assert.Empty(_llm.Requests);
        Assert.Empty(_said);
        Assert.Contains($"{Moments.SilenceLine}: no key", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_WithFewerThanTenOfTheHoursExchangesLeft_MakesNoRequest()
    {
        for (var i = 0; i < ExchangeBudget.Most - Moments.Leave + 1; i++)
        {
            Assert.True(_budget.TryStart());
        }

        Assert.Equal(MomentOutcome.Paused, await _moments.OpenAsync(Moment.SessionStart, exchange: TestContext.Current.CancellationToken));

        Assert.Empty(_llm.Requests);
        Assert.Contains($"{Moments.SilenceLine}: the hourly bound", Log(), StringComparison.Ordinal);
        Assert.True(_budget.TryStart());
    }

    [Fact]
    public async Task Open_TheExchangeEndedBeforeTheAnswer_IsSilence()
    {
        using var exchange = new CancellationTokenSource();
        _llm.Responses.Enqueue((_, _, _) =>
        {
            exchange.Cancel();
            return Task.FromResult(new LlmResponse([new TextBlock("Home again.")], "end_turn", 100, 20));
        });

        Assert.Equal(MomentOutcome.MovedOn, await _moments.OpenAsync(Moment.BackInPort, exchange: exchange.Token));

        Assert.Empty(_said);
        Assert.Contains($"{Moments.SilenceLine}: the player moved on", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_ARequestThatHangs_TimesOut_InSilence()
    {
        _llm.Hang();

        var open = _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);
        Assert.True(SpinWait.SpinUntil(() => _llm.Requests.Count == 1 && _time.Pending >= 2, TimeSpan.FromSeconds(10)));
        _time.FireAll();

        Assert.Equal(MomentOutcome.TimedOut, await open.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Empty(_said);
    }

    [Fact]
    public async Task Open_TheTranscript_RecordsTheMoment_AndWhetherItPassedInSilence()
    {
        _llm.Answer("Home again.");
        await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);
        _llm.Answer("[quiet]");
        await _moments.OpenAsync(Moment.FightOver, exchange: TestContext.Current.CancellationToken);

        Assert.Equal(2, _transcript.Count);
        Assert.Equal(("moment", "Moment: back in port. One sentence and never a second, or [quiet].", Moments.SpokenLine), (_transcript[0].Source, _transcript[0].Words, _transcript[0].Ending));
        Assert.Equal(["Home again."], _transcript[0].Answer);
        Assert.Single(_transcript[0].Requests);
        Assert.Equal(("Moment: a fight just ended. One sentence and never a second, or [quiet].", $"{Moments.SilenceLine}: [quiet]"), (_transcript[1].Words, _transcript[1].Ending));
        Assert.Empty(_transcript[1].Answer);
    }

    /// <summary>
    /// DATA-31: a remark is carried to the next exchange as Mags's last answer, unasked, with no words of the player's,
    /// and never to the log, nor after five quiet minutes or the shutdown.
    /// </summary>
    [Fact]
    public async Task Open_ARemark_IsCarriedToTheNextExchangeAsUnasked_AndNeverToTheLog()
    {
        _llm.Answer("Fancy a bevvy, MARKERREMARK?");
        await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);
        _llm.Answer("Sound.");
        await _answers.AskAsync("go on then", TestContext.Current.CancellationToken);

        Assert.EndsWith("You said last, unasked: \"Fancy a bevvy, MARKERREMARK?\". The player said: go on then", Opening(1), StringComparison.Ordinal);
        Assert.DoesNotContain(Answers.EarlierLine, Opening(1), StringComparison.Ordinal);
        Assert.Equal(1, Regex.Count(Log(), Answers.AnsweredLine));
        Assert.DoesNotContain("MARKER", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_ARemark_IsNotCarriedAfterFiveQuietMinutes_OrTheShutdown()
    {
        _llm.Answer("Fancy a bevvy, MARKERREMARK?");
        await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);
        _time.Advance(FollowUps.Quiet);
        _llm.Answer("Sound.");
        await _answers.AskAsync("go on then", TestContext.Current.CancellationToken);

        _llm.Answer("Fancy a bevvy, MARKERREMARK?");
        await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);
        _followUps.Forget();
        _llm.Answer("Sound.");
        await _answers.AskAsync("go on then", TestContext.Current.CancellationToken);

        Assert.DoesNotContain("MARKER", Opening(1), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Opening(3), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_ARemarkNeverHeard_IsNotCarried()
    {
        _llm.Answer("Which ship?");
        await _answers.AskAsync("how much fuel did she burn", TestContext.Current.CancellationToken);
        Heard = false;
        _llm.Answer("Fancy a bevvy, la?");

        Assert.Equal(MomentOutcome.Spoken, await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken));

        Assert.Equal(("Which ship?", false), (_followUps.Held().Answer, _followUps.Held().Unasked));
    }

    [Fact]
    public async Task Open_APassedMoment_ChangesNothingHeld()
    {
        _llm.Answer("Which ship?");
        await _answers.AskAsync("how much fuel did she burn", TestContext.Current.CancellationToken);
        _llm.Answer("[quiet]");
        await _moments.OpenAsync(Moment.BackInPort, exchange: TestContext.Current.CancellationToken);

        Assert.Equal(("Which ship?", false), (_followUps.Held().Answer, _followUps.Held().Unasked));
    }

    private string Log() => _logText.ToString();

    private string Opening(int request) => Assert.IsType<TextBlock>(_llm.Requests[request].Messages[0].Content[0].Value).Text;
}
