using Mags.Logging;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class SpeakerTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly List<string> _events = [];
    private readonly List<SpokenLine> _lines = [];
    private readonly StringWriter _logText = new();
    private readonly TimerTime _time = new();
    private readonly FakeAudioOutput _output = new();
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
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Start_WithClipsMissing_SaysSo()
    {
        _speaker.Start();

        Assert.True(_speaker.ClipsMissing);
    }

    [Fact]
    public void HasVoice_IsFalseOnlyForTheSilentVoice()
    {
        using var silent = NewSpeaker(SilentVoice.Instance);

        Assert.True(_speaker.HasVoice);
        Assert.False(silent.HasVoice);
    }

    [Fact]
    public void Say_AClipPlaced_PlaysIt()
    {
        PlaceClips();
        _speaker.Start();

        _speaker.Say(new ClipSaying("say_again"));
        Quiet();

        Assert.False(_speaker.ClipsMissing);
        Assert.NotEmpty(_output.Samples);
        Assert.Contains("The clip say_again played", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain(_events, e => e.StartsWith("clip", StringComparison.Ordinal));
    }

    [Fact]
    public void Say_AClipMissing_HasASystemSoundStandIn()
    {
        _speaker.Start();

        _speaker.Say(new ClipSaying("no_focus"));
        Quiet();

        Assert.Equal(["clip no_focus"], _events);
        Assert.Contains("A system sound stood in for the clip no_focus", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void AClipsEnd_IsToldOnceItHasPlayed_AfterTheClipAheadOfIt()
    {
        PlaceClips();
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new ClipSaying("say_again", Ended: began => _events.Add($"say_again ended {began}")));
        _speaker.Say(new ClipSaying("confirm_eject", Ended: began => _events.Add($"confirm_eject ended {began}")));
        Assert.Empty(_events);
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["say_again ended True", "confirm_eject ended True"], _events);
        Assert.True(Log().IndexOf("The clip confirm_eject played", StringComparison.Ordinal) > Log().IndexOf("The clip say_again played", StringComparison.Ordinal));
    }

    [Fact]
    public void AClipsEnd_WithASystemSoundStandingIn_SaysItDidNotPlay()
    {
        _speaker.Start();

        _speaker.Say(new ClipSaying("confirm_eject", Ended: began => _events.Add($"ended {began}")));
        Quiet();

        Assert.Equal(["clip confirm_eject", "ended False"], _events);
    }

    [Fact]
    public void AClipsEnd_WithTheSpeakerOff_IsToldAtOnce()
    {
        _speaker.Say(new ClipSaying("confirm_eject", Ended: began => _events.Add($"ended {began}")));

        Assert.Equal(["ended False"], _events);
    }

    [Fact]
    public void AClipsEnd_DroppedBySilence_SaysItDidNotPlay()
    {
        PlaceClips();
        _speaker.Start();
        _speaker.Hold(true);
        _speaker.Say(new ClipSaying("confirm_eject", Ended: began => _events.Add($"ended {began}")));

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
    public void Say_TextThroughTheSilentVoice_IsShownSentenceBySentence_WhileTheClipsStillPlay()
    {
        PlaceClips();
        using var speaker = NewSpeaker(SilentVoice.Instance);
        speaker.Start();
        speaker.Hold(true);

        speaker.Say(new ClipSaying("say_again"));
        speaker.Say(new TextSaying("First one. Second two."));
        speaker.Hold(false);
        ReadThrough(1, checkBefore: () => Assert.Equal(2, _lines.Count));
        ReadThrough(2, checkBefore: () => Assert.Equal(3, _lines.Count));
        Assert.True(speaker.WaitUntilQuiet(Wait));

        Assert.Equal(
            [
                new SpokenLine(SpokenKind.Clip, "Say again."),
                new SpokenLine(SpokenKind.Answer, "First one."),
                new SpokenLine(SpokenKind.Answer, "Second two."),
            ],
            _lines);
        Assert.NotEmpty(_output.Samples);
        Assert.Equal([TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(2.1)], _time.Dues);
        Assert.Contains("The clip say_again played", Log(), StringComparison.Ordinal);
        Assert.Contains("Showed 2 sentences of Answer text, 0 of them said aloud", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Queue_PlaysAnAnswerBeforeACalloutBeforeADebrief()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("Two.", SpeechPriority.Debrief));
        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
        _speaker.Say(new ClipSaying("no_focus"));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["clip no_focus", "clip hydrogen_tight", "say Two."], _events);
    }

    [Fact]
    public void Queue_PlaysARemarkLast_AndShowsItAsAnAnswer()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("First one.", SpeechPriority.Remark));
        _speaker.Say(new TextSaying("Two.", SpeechPriority.Debrief));
        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["clip hydrogen_tight", "say Two.", "say First one."], _events);
        Assert.Equal(new SpokenLine(SpokenKind.Answer, "First one."), _lines[^1]);
    }

    [Fact]
    public void Remark_LetsACalloutInBetweenItsSentences()
    {
        CalloutDuring("First one.");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Remark));
        Quiet();

        Assert.Equal(["say First one.", "clip hydrogen_tight", "say Second two."], _events);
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
    public void Busy_SaysWhetherASayingOfThePriorityWaitsOrPlays()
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
    public void Queue_RaisesEachLineAsItStarts_WithAClipsWordsAndASentenceAsWritten()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Debrief));
        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
        _speaker.Say(new ClipSaying("no_focus"));
        _speaker.Say(new TextSaying("Mining made 12,400 aUEC."));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(
            [
                new SpokenLine(SpokenKind.Clip, "The game needs the focus."),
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

        _speaker.Say(new ClipSaying("no_focus"));
        _speaker.Say(new TextSaying("First one."));
        _speaker.Hold(false);

        Assert.True(quiet.Wait(Wait, TestContext.Current.CancellationToken));
        Assert.Equal(2, _lines.Count);
        Assert.Equal(1, finished);
    }

    [Fact]
    public void Callout_Dropped_RaisesNoLine()
    {
        _speaker.Start();

        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout, () => false));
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

        Assert.Equal(["say First one.", "clip hydrogen_tight", "say Second two."], _events);
    }

    [Fact]
    public void Answer_LetsNoCalloutInBetweenItsSentences()
    {
        CalloutDuring("First one.");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two."));
        Quiet();

        Assert.Equal(["say First one.", "say Second two.", "clip hydrogen_tight"], _events);
    }

    [Fact]
    public void AnAnswerQueuedWhole_PressedInItsFirstSentence_PlaysNoneOfTheRest()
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
    public void Remark_InTheSilentMode_IsBegunAsItsFirstLineIsShown()
    {
        var begun = 0;
        _speaker.SetSilent(true);
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Remark, Begun: () => begun++));
        ReadThrough(1);
        ReadThrough(2);
        Quiet();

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
    public void AnAnswerWhoseExchangeRuns_PlaysInFull()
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
    public void Hold_StopsWhatPlays_AndDropsIt()
    {
        PlaceClips();
        _speaker.Start();
        _output.Playing.Reset();

        _speaker.Say(new ClipSaying("say_again"));
        Assert.True(_output.Draining.Wait(Wait, TestContext.Current.CancellationToken));
        _speaker.Hold(true);
        _speaker.Hold(false);
        Quiet();

        Assert.Contains("stopped by a press, and dropped: the clip say_again", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("The clip say_again played", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Hold_LetsNothingStart_UntilReleased()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new ClipSaying("no_focus"));

        Assert.False(_speaker.WaitUntilQuiet(TimeSpan.FromMilliseconds(200)));
        Assert.Empty(_events);
        _speaker.Hold(false);
        Quiet();
        Assert.Equal(["clip no_focus"], _events);
    }

    [Fact]
    public void Callout_ThatWaitedThirtySeconds_IsDropped()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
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

        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout, StillDue: () => false));
        Quiet();

        Assert.Empty(_events);
        Assert.Contains("was dropped, since its condition is gone", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void CheckAgain_ClipsPlacedMeanwhile_ArePlayed()
    {
        _speaker.Start();
        _speaker.Say(new ClipSaying("say_again"));
        Quiet();
        Assert.True(_speaker.ClipsMissing);

        PlaceClips();
        _speaker.CheckAgain();
        _speaker.Say(new ClipSaying("say_again"));
        Quiet();

        Assert.False(_speaker.ClipsMissing);
        Assert.Equal(["clip say_again"], _events);
        Assert.Contains("The clip say_again played", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void CheckAgain_BeforeTheStartOrAfterTheExit_DoesNothing()
    {
        _speaker.CheckAgain();
        Assert.False(_speaker.ClipsMissing);

        _speaker.Start();
        _speaker.Dispose();
        _speaker.CheckAgain();

        Assert.DoesNotContain("Checked the clips again", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Dispose_SaysNothingMore_AndNoStartFollows()
    {
        _speaker.Start();
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        _speaker.Dispose();
        _speaker.Say(new ClipSaying("no_focus"));
        _speaker.Start();
        _speaker.Dispose();

        Assert.Equal(["say First one."], _events);
    }

    [Fact]
    public void Playback_ThatFails_IsLogged_AndTheQueueGoesOn()
    {
        PlaceClips();
        _speaker.Start();
        _output.Fail = true;

        _speaker.Say(new ClipSaying("say_again"));
        Quiet();
        _output.Fail = false;
        _speaker.Say(new ClipSaying("cancelled"));
        Quiet();

        Assert.Contains("Playback failed", Log(), StringComparison.Ordinal);
        Assert.Contains("The clip cancelled played", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Saying_ThatThrowsUnexpectedly_IsLoggedByItsType_AndTheQueueGoesOn()
    {
        _speaker.Start();
        _speaker.Hold(true);

        _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout, () => throw new FormatException("MARKER")));
        _speaker.Say(new ClipSaying("no_focus", SpeechPriority.Debrief));
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(["clip no_focus"], _events);
        Assert.Contains("Speaking failed, so this was dropped: the clip hydrogen_tight: FormatException", Log(), StringComparison.Ordinal);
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

    [Fact]
    public void Silent_EachSayingShowsItsLinesForTheirReadingTime_AndPlaysNothing()
    {
        PlaceClips();
        _speaker.SetSilent(true);
        _speaker.Start();
        _speaker.Hold(true);
        _speaker.Say(new ClipSaying("no_focus", Ended: began => _events.Add($"ended {began}")));
        _speaker.Say(new ToneSaying());
        _speaker.Say(new TextSaying("First one. Second two."));

        _speaker.Hold(false);
        ReadThrough(1, checkBefore: () =>
        {
            // The clip's line shows, and its end waits for its reading time.
            Assert.Single(_lines);
            Assert.Empty(_events);
        });
        ReadThrough(2);
        ReadThrough(3);
        Quiet();

        Assert.Equal(
            [
                new SpokenLine(SpokenKind.Clip, "The game needs the focus."),
                new SpokenLine(SpokenKind.Answer, "First one."),
                new SpokenLine(SpokenKind.Answer, "Second two."),
            ],
            _lines);
        Assert.Equal([TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(2.1), TimeSpan.FromSeconds(2.1)], _time.Dues);
        Assert.Equal(["ended True"], _events);
        Assert.Empty(_output.Samples);
        Assert.Contains("The tone was not played, since the silent mode is on", Log(), StringComparison.Ordinal);
        Assert.Contains("Showed 2 sentences of Answer text, 0 of them said aloud", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("First", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Silent_APressDuringALinesReadingTime_DropsTheRest()
    {
        _speaker.SetSilent(true);
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two."));
        Assert.True(SpinWait.SpinUntil(() => _time.Dues.Count == 1, Wait));
        _speaker.Hold(true);
        _speaker.Hold(false);
        Quiet();

        Assert.Single(_lines);
        Assert.Contains("stopped by a press, and dropped", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Silent_SwitchedOff_HandsTheNextSayingToTheVoice()
    {
        _speaker.SetSilent(true);
        _speaker.Start();
        Quiet();

        _speaker.SetSilent(false);
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        Assert.Equal(["say First one."], _events);
        Assert.Empty(_time.Dues);
    }

    [Fact]
    public void Silent_SwitchedOnWhileRunning_ShowsTheNextSaying_AndHandsTheVoiceNothing()
    {
        _speaker.Start();

        _speaker.SetSilent(true);
        _speaker.Say(new TextSaying("First one."));
        ReadThrough(1);
        Quiet();

        Assert.Equal([new SpokenLine(SpokenKind.Answer, "First one.")], _lines);
        Assert.Empty(_events);
    }

    private Speaker NewSpeaker(ISpeechSynthesis voice)
    {
        var speaker = new Speaker(_output, voice, new ClipFiles(_folder), StandIn, _time, new AppLog(_logText, TimeProvider.System, profile: null));
        speaker.Started += _lines.Add;
        return speaker;
    }

    private void StandIn(string clip)
    {
        lock (_events)
        {
            _events.Add($"clip {clip}");
        }
    }

    /// <summary>Queues a callout as the voice says <paramref name="sentence"/>, so that it waits while the sentence plays.</summary>
    private void CalloutDuring(string sentence) =>
        _voice.Saying = said =>
        {
            if (said == sentence)
            {
                _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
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

    private void Quiet() => Assert.True(_speaker.WaitUntilQuiet(Wait));

    private string Log() => _logText.ToString();

    private void PlaceClips() => ClipFilesTests.PlaceAll(_folder);
}
