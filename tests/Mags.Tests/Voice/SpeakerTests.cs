using Mags.Logging;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class SpeakerTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly List<string> _events = [];
    private readonly List<SpokenLine> _lines = [];
    private readonly StringWriter _logText = new();
    private readonly TimerTime _time = new();
    private readonly FakeVoice _voice;
    private readonly Speaker _speaker;

    public SpeakerTests()
    {
        _voice = new FakeVoice(_events);
        _speaker = NewSpeaker(_voice);
    }

    public void Dispose()
    {
        _speaker.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void HasVoice_IsFalseOnlyForTheSilentVoice()
    {
        using var silent = NewSpeaker(SilentVoice.Instance);

        Assert.True(_speaker.HasVoice);
        Assert.False(silent.HasVoice);
    }

    [Fact]
    public void Say_AFixedLine_ShowsItsWordsForTheirReadingTime_AndLogsOnlyItsName()
    {
        _speaker.Start();

        _speaker.Say(new LineSaying("no_focus"));
        ReadThrough(1, checkBefore: () => Assert.Equal([new SpokenLine(SpokenKind.Fixed, "The game needs the focus.")], _lines));
        Quiet();

        Assert.Equal([TimeSpan.FromSeconds(3)], _time.Dues);
        Assert.Contains("The line no_focus was shown", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("focus.", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Say_ACalloutARefusalAndAnAnswer_ShowsEachForItsReadingTime_WithNoSetting()
    {
        using var speaker = NewSpeaker(SilentVoice.Instance);
        speaker.Start();
        speaker.Hold(true);
        speaker.Say(new LineSaying(FixedLines.HydrogenTight, SpeechPriority.Callout));
        speaker.Say(new LineSaying(FixedLines.Refused));
        speaker.Say(new TextSaying("Mining made twelve."));

        speaker.Hold(false);
        ReadThrough(1, checkBefore: () => Assert.Single(_lines));
        ReadThrough(2, checkBefore: () => Assert.Equal(2, _lines.Count));
        ReadThrough(3, checkBefore: () => Assert.Equal(3, _lines.Count));
        Assert.True(speaker.WaitUntilQuiet(Wait));

        Assert.Equal(
            [
                new SpokenLine(SpokenKind.Fixed, "The game refused that."),
                new SpokenLine(SpokenKind.Answer, "Mining made twelve."),
                new SpokenLine(SpokenKind.Callout, "Hydrogen is tight for this trip."),
            ],
            _lines);
        Assert.Equal([TimeSpan.FromSeconds(2.7), TimeSpan.FromSeconds(2.4), TimeSpan.FromSeconds(3.3)], _time.Dues);
        Assert.Contains("Showed 1 sentences of Answer text, 0 of them said aloud", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void AFixedLinesEnd_IsToldOnceItsReadingTimeRanOut_AfterTheLineAheadOfIt()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new LineSaying("say_again", Ended: began => _events.Add($"say_again ended {began}")));
        _speaker.Say(new LineSaying("confirm_eject", Ended: began => _events.Add($"confirm_eject ended {began}")));
        _speaker.Hold(false);
        ReadThrough(1, checkBefore: () => Assert.Equal(["show Say again."], _events));
        ReadThrough(2);
        Quiet();

        Assert.Equal(["show Say again.", "say_again ended True", "show Eject? Say confirm.", "confirm_eject ended True"], _events);
    }

    [Fact]
    public void AFixedLineNotInTheTable_IsNotShown_AndSaysItDidNotBegin()
    {
        _speaker.Start();

        _speaker.Say(new LineSaying("not_a_line", Ended: began => _events.Add($"ended {began}")));
        Quiet();

        Assert.Equal(["ended False"], _events);
        Assert.Empty(_lines);
    }

    [Fact]
    public void AFixedLinesEnd_WithTheSpeakerOff_IsToldAtOnce()
    {
        _speaker.Say(new LineSaying("confirm_eject", Ended: began => _events.Add($"ended {began}")));

        Assert.Equal(["ended False"], _events);
    }

    [Fact]
    public void AFixedLinesEnd_DroppedBySilence_SaysItDidNotBegin()
    {
        _speaker.Start();
        _speaker.Hold(true);
        _speaker.Say(new LineSaying("confirm_eject", Ended: began => _events.Add($"ended {began}")));

        _speaker.Silence();

        Assert.Equal(["ended False"], _events);
    }

    [Fact]
    public void Say_Text_HandsEachSentenceToTheVoiceAsWritten()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Mining made 12,400 aUEC. Say again!"));
        Quiet();

        Assert.Equal(["say Mining made 12,400 aUEC.", "say Say again!"], _events);
        Assert.Equal([new SpokenLine(SpokenKind.Answer, "Mining made 12,400 aUEC."), new SpokenLine(SpokenKind.Answer, "Say again!")], _lines);
    }

    [Fact]
    public void Say_TextWithAGameThirteenCharacter_HandsTheVoiceItTakenOut_AndShowsTheSentenceAsWritten()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Docked at Port‮ Olisar."));
        Quiet();

        Assert.Equal(["say Docked at Port Olisar."], _events);
        Assert.Equal([new SpokenLine(SpokenKind.Answer, "Docked at Port‮ Olisar.")], _lines);
    }

    [Fact]
    public void Say_TextWithAnAbbreviation_SplitsItAsWritten()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Mining made No. 12,400 as Sr. Contractor. Say again!"));
        Quiet();

        Assert.Equal(["say Mining made No. 12,400 as Sr. Contractor.", "say Say again!"], _events);
    }

    [Fact]
    public void Say_TextTheVoiceSays_IsNotHeldForAReadingTime_AndLogsOnlyTheCounts()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Mining made twelve."));
        Quiet();

        Assert.Empty(_time.Dues);
        Assert.Contains("Showed 1 sentences of Answer text, 1 of them said aloud", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("Mining", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Say_TextThroughTheSilentVoice_IsShownSentenceBySentence_AfterAFixedLine()
    {
        using var speaker = NewSpeaker(SilentVoice.Instance);
        speaker.Start();
        speaker.Hold(true);

        speaker.Say(new LineSaying("say_again"));
        speaker.Say(new TextSaying("First one. Second two."));
        speaker.Hold(false);
        ReadThrough(1, checkBefore: () => Assert.Single(_lines));
        ReadThrough(2, checkBefore: () => Assert.Equal(2, _lines.Count));
        ReadThrough(3, checkBefore: () => Assert.Equal(3, _lines.Count));
        Assert.True(speaker.WaitUntilQuiet(Wait));

        Assert.Equal(
            [
                new SpokenLine(SpokenKind.Fixed, "Say again."),
                new SpokenLine(SpokenKind.Answer, "First one."),
                new SpokenLine(SpokenKind.Answer, "Second two."),
            ],
            _lines);
        Assert.Equal([TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(2.1)], _time.Dues);
        Assert.Contains("Showed 2 sentences of Answer text, 0 of them said aloud", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("First", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Say_APressDuringALinesReadingTime_DropsTheRest()
    {
        using var speaker = NewSpeaker(SilentVoice.Instance);
        speaker.Start();

        speaker.Say(new TextSaying("First one. Second two."));
        Assert.True(SpinWait.SpinUntil(() => _time.Dues.Count == 1, Wait));
        speaker.Hold(true);
        speaker.Hold(false);
        Assert.True(speaker.WaitUntilQuiet(Wait));

        Assert.Single(_lines);
        Assert.Contains("stopped by a press, and dropped", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Hold_StopsTheFixedLineShown_AndDropsIt()
    {
        _speaker.Start();

        _speaker.Say(new LineSaying("say_again"));
        Assert.True(SpinWait.SpinUntil(() => _time.Dues.Count == 1, Wait));
        _speaker.Hold(true);
        _speaker.Hold(false);
        Quiet();

        Assert.Contains("stopped by a press, and dropped: the line say_again", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("The line say_again was shown", Log(), StringComparison.Ordinal);
    }
    [Fact]
    public void Queue_ShowsAnAnswerBeforeACalloutBeforeADebrief()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("Two.", SpeechPriority.Debrief));
        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout));
        _speaker.Say(new LineSaying("no_focus"));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["show The game needs the focus.", "show Hydrogen is tight for this trip.", "say Two."], _events);
    }

    [Fact]
    public void Queue_ShowsARemarkLast_AsAnAnswer()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark));
        _speaker.Say(new TextSaying("Two.", SpeechPriority.Debrief));
        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["show Hydrogen is tight for this trip.", "say Two.", "say First one."], _events);
        Assert.Equal(new SpokenLine(SpokenKind.Answer, "First one."), _lines[^1]);
    }

    [Fact]
    public void Remark_LetsACalloutInBetweenItsSentences()
    {
        CalloutDuring("First one.");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Remark));
        Quiet();

        Assert.Equal(["say First one.", "show Hydrogen is tight for this trip.", "say Second two."], _events);
    }

    [Fact]
    public void Remark_OfAnEndedExchange_IsDropped()
    {
        using var exchange = new CancellationTokenSource();
        exchange.Cancel();
        _speaker.Start();

        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark, Exchange: exchange.Token));
        Quiet();

        Assert.Empty(_lines);
    }

    [Fact]
    public void Remark_ThatWaitedThirtySeconds_IsDropped()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark));
        _time.Advance(TimeSpan.FromSeconds(31));
        _speaker.Hold(false);
        Quiet();

        Assert.Empty(_lines);
        Assert.Contains("A remark was dropped, since it waited too long", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Remark_WhoseConditionIsGone_IsDropped_AndOneStillDuePlays()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark, StillDue: () => false));
        _speaker.Say(new TextSaying("Second two.", SpeechPriority.Remark, StillDue: () => true));
        Quiet();

        Assert.Equal(["say Second two."], _events);
        Assert.Contains("A remark was dropped, since its condition is gone", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Busy_SaysWhetherASayingOfThePriorityWaitsOrIsShown()
    {
        using var playing = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _voice.Saying = _ =>
        {
            playing.Set();
            release.Wait(Wait, TestContext.Current.CancellationToken);
        };
        _speaker.Start();
        _speaker.Hold(true);
        Assert.False(_speaker.Busy(SpeechPriority.Debrief));

        _speaker.Say(new TextSaying("Two.", SpeechPriority.Debrief));
        Assert.True(_speaker.Busy(SpeechPriority.Debrief));
        Assert.False(_speaker.Busy(SpeechPriority.Callout));

        _speaker.Hold(false);
        Assert.True(playing.Wait(Wait, TestContext.Current.CancellationToken));
        Assert.True(_speaker.Busy(SpeechPriority.Debrief));
        release.Set();
        Quiet();

        Assert.False(_speaker.Busy(SpeechPriority.Debrief));
    }

    [Fact]
    public void Queue_RaisesEachLineAsItStarts_WithAFixedLinesWordsAndASentenceAsWritten()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Debrief));
        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout));
        _speaker.Say(new LineSaying("no_focus"));
        _speaker.Say(new TextSaying("Mining made 12,400 aUEC."));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(
            [
                new SpokenLine(SpokenKind.Fixed, "The game needs the focus."),
                new SpokenLine(SpokenKind.Answer, "Mining made 12,400 aUEC."),
                new SpokenLine(SpokenKind.Callout, "Hydrogen is tight for this trip."),
                new SpokenLine(SpokenKind.Debrief, "First one."),
                new SpokenLine(SpokenKind.Debrief, "Second two."),
            ],
            _lines);
    }

    [Fact]
    public void Queue_GoneQuietAfterItsLines_SaysItFinishedOnce()
    {
        var finished = 0;
        using var quiet = new ManualResetEventSlim();
        _speaker.Finished += () =>
        {
            Interlocked.Increment(ref finished);
            quiet.Set();
        };
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new LineSaying("no_focus"));
        _speaker.Say(new TextSaying("First one."));
        _speaker.Hold(false);
        ReadThrough(1);

        Assert.True(quiet.Wait(Wait, TestContext.Current.CancellationToken));
        Assert.Equal(2, _lines.Count);
        Assert.Equal(1, finished);
    }

    [Fact]
    public void Callout_Dropped_RaisesNoLine()
    {
        _speaker.Start();

        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout, () => false));
        Quiet();

        Assert.Empty(_lines);
    }

    [Fact]
    public void Debrief_LetsACalloutInBetweenItsSentences()
    {
        CalloutDuring("First one.");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Debrief));
        Quiet();

        Assert.Equal(["say First one.", "show Hydrogen is tight for this trip.", "say Second two."], _events);
    }

    [Fact]
    public void Answer_LetsNoCalloutInBetweenItsSentences()
    {
        CalloutDuring("First one.");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two."));
        Quiet();

        Assert.Equal(["say First one.", "say Second two.", "show Hydrogen is tight for this trip."], _events);
    }

    [Fact]
    public void AnAnswerQueuedWhole_PressedInItsFirstSentence_ShowsNoneOfTheRest()
    {
        // A round-2 answer is queued whole; the press in its first sentence ends its exchange, as CommandRunner does.
        using var exchange = new CancellationTokenSource();
        using var cut = new ManualResetEventSlim();
        _voice.Saying = sentence =>
        {
            if (sentence == "First one.")
            {
                _speaker.Hold(true);
                exchange.Cancel();
                cut.Set();
            }
        };
        _speaker.Start();
        _speaker.Hold(true);
        foreach (var sentence in (string[])["First one.", "Second two.", "Two one."])
        {
            _speaker.Say(new TextSaying(sentence, Exchange: exchange.Token));
        }

        _speaker.Hold(false);
        Assert.True(cut.Wait(Wait, TestContext.Current.CancellationToken));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["say First one."], _events);
        Assert.Equal([new SpokenLine(SpokenKind.Answer, "First one.")], _lines);
        Assert.Equal(2, Log().Split("An answer's text was dropped, since its exchange had ended").Length - 1);
    }

    [Fact]
    public void Hold_InAnAnswerOfAnExchangeNotEnded_SaysItCutAnAnswer()
    {
        using var exchange = new CancellationTokenSource();
        using var cut = new ManualResetEventSlim();
        var pressCut = false;
        _voice.Saying = sentence =>
        {
            if (sentence == "First one.")
            {
                pressCut = _speaker.Hold(true);
                cut.Set();
            }
        };
        _speaker.Start();

        _speaker.Say(new TextSaying("First one.", Exchange: exchange.Token));
        Assert.True(cut.Wait(Wait, TestContext.Current.CancellationToken));
        _speaker.Hold(false);
        Quiet();

        Assert.True(pressCut);
    }

    [Fact]
    public void Hold_WithOnlyARemarkOfAnExchangeNotEndedWaiting_SaysItCutNoAnswer()
    {
        using var exchange = new CancellationTokenSource();
        _speaker.Start();
        _speaker.Hold(true);
        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark, Exchange: exchange.Token));

        Assert.False(_speaker.Hold(true));
    }

    [Fact]
    public void Remark_BegunOnce_AsItsFirstSentenceStarts_AndNeverWhenDropped()
    {
        var begun = 0;
        using var ended = new CancellationTokenSource();
        ended.Cancel();
        _speaker.Start();

        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark, () => begun++, Exchange: ended.Token));
        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Remark, Begun: () => begun++));
        Quiet();

        Assert.Equal(1, begun);
    }

    [Fact]
    public void Remark_ThroughTheSilentVoice_IsBegunAsItsFirstLineIsShown()
    {
        var begun = 0;
        using var speaker = NewSpeaker(SilentVoice.Instance);
        speaker.Start();

        speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Remark, Begun: () => begun++));
        ReadThrough(1);
        ReadThrough(2);
        Assert.True(speaker.WaitUntilQuiet(Wait));

        Assert.Equal(1, begun);
        Assert.Equal(2, _lines.Count);
    }

    [Fact]
    public void Hold_WithAnAnswerOfAnExchangeNotEndedWaiting_SaysItCutAnAnswer()
    {
        using var exchange = new CancellationTokenSource();
        _speaker.Start();
        _speaker.Hold(true);
        _speaker.Say(new TextSaying("First one.", Exchange: exchange.Token));

        Assert.True(_speaker.Hold(true));
    }

    [Fact]
    public void Hold_WithNoAnswerToSpeak_SaysItCutNone()
    {
        using var exchange = new CancellationTokenSource();
        _speaker.Start();
        _speaker.Say(new TextSaying("First one.", Exchange: exchange.Token));
        Quiet();

        // Spoken in full, then a debrief and an answer whose exchange ended wait: none is an answer still to be spoken.
        _speaker.Hold(true);
        _speaker.Say(new TextSaying("Second two.", SpeechPriority.Debrief));
        exchange.Cancel();
        _speaker.Say(new TextSaying("Two one.", Exchange: exchange.Token));

        Assert.False(_speaker.Hold(true));
    }

    [Fact]
    public void AnAnswerWhoseExchangeRuns_IsShownInFull()
    {
        using var exchange = new CancellationTokenSource();
        _speaker.Start();
        _speaker.Hold(true);
        foreach (var sentence in (string[])["First one.", "Second two.", "Two one."])
        {
            _speaker.Say(new TextSaying(sentence, Exchange: exchange.Token));
        }

        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["say First one.", "say Second two.", "say Two one."], _events);
    }

    [Fact]
    public void Hold_LetsNothingStart_UntilReleased()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new LineSaying("no_focus"));

        Assert.False(_speaker.WaitUntilQuiet(TimeSpan.FromMilliseconds(200)));
        Assert.Empty(_events);
        _speaker.Hold(false);
        Quiet();
        Assert.Equal(["show The game needs the focus."], _events);
    }

    [Fact]
    public void Callout_ThatWaitedThirtySeconds_IsDropped()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout));
        _time.Advance(TimeSpan.FromSeconds(31));
        _speaker.Hold(false);
        Quiet();

        Assert.Empty(_events);
        Assert.Contains("The callout hydrogen_tight was dropped, since it waited too long", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Callout_WhoseConditionIsGone_IsDropped()
    {
        _speaker.Start();

        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout, StillDue: () => false));
        Quiet();

        Assert.Empty(_events);
        Assert.Contains("was dropped, since its condition is gone", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Dispose_SaysNothingMore_AndNoStartFollows()
    {
        _speaker.Start();
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        _speaker.Dispose();
        _speaker.Say(new LineSaying("no_focus"));
        _speaker.Start();
        _speaker.Dispose();

        Assert.Equal(["say First one."], _events);
    }

    [Fact]
    public void Saying_ThatThrowsUnexpectedly_IsLoggedByItsType_AndTheQueueGoesOn()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout, () => throw new FormatException("MARKER")));
        _speaker.Say(new LineSaying("no_focus", SpeechPriority.Debrief));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["show The game needs the focus."], _events);
        Assert.Contains("Speaking failed, so this was dropped: the line hydrogen_tight: FormatException", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Voice_ThatThrowsUnexpectedly_IsLoggedByItsType_AndTheQueueGoesOn()
    {
        _voice.Saying = _ => throw new FormatException("MARKER");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one."));
        Quiet();
        _voice.Saying = null;
        _speaker.Say(new TextSaying("Second two."));
        Quiet();

        Assert.Equal(["say First one.", "say Second two."], _events);
        Assert.Contains("Speaking failed, so this was dropped: Answer text: FormatException", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log(), StringComparison.Ordinal);
    }

    private Speaker NewSpeaker(ISpeechSynthesis voice)
    {
        var speaker = new Speaker(voice, _time, new AppLog(_logText, TimeProvider.System, profile: null));
        speaker.Started += line =>
        {
            _lines.Add(line);
            if (line.Kind is SpokenKind.Fixed or SpokenKind.Callout)
            {
                lock (_events)
                {
                    _events.Add($"show {line.Text}");
                }
            }
        };
        return speaker;
    }

    /// <summary>Queues a callout as the voice says <paramref name="sentence"/>, so that it waits while the sentence is shown.</summary>
    private void CalloutDuring(string sentence) =>
        _voice.Saying = said =>
        {
            if (said == sentence)
            {
                _speaker.Say(new LineSaying("hydrogen_tight", SpeechPriority.Callout));
            }
        };

    /// <summary>
    /// Waits until the <paramref name="count"/>th line's reading time has begun, checks what it is given, and ends it.
    /// </summary>
    private void ReadThrough(int count, Action? checkBefore = null)
    {
        Assert.True(SpinWait.SpinUntil(() => _time.Dues.Count >= count, Wait));
        checkBefore?.Invoke();
        _time.FireAll();
    }

    /// <summary>Waits until the speaker is quiet, ending each reading time as it begins.</summary>
    private void Quiet()
    {
        var until = DateTime.UtcNow + Wait;
        while (!_speaker.WaitUntilQuiet(TimeSpan.FromMilliseconds(10)))
        {
            Assert.True(DateTime.UtcNow < until, "The speaker did not go quiet");
            _time.FireAll();
        }
    }

    private string Log() => _logText.ToString();
}