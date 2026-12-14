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
    private readonly FakeSynthesisLoader _voice;
    private readonly Speaker _speaker;

    public SpeakerTests()
    {
        var words = new Lexicon(["first", "one", "second", "two", "mining", "made", "twelve", "thousand", "four", "hundred", "auec", "say", "again"]);
        _voice = new FakeSynthesisLoader(words, _events);
        _speaker = new Speaker(_output, _voice, new ClipFiles(_folder), StandIn, _time, new AppLog(_logText, TimeProvider.System, profile: null));
        _speaker.Started += _lines.Add;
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
    public void Start_WithClipsAndVoiceMissing_SaysSo()
    {
        _voice.Present = false;

        _speaker.Start();

        Assert.True(_speaker.ClipsMissing);
        Assert.True(_speaker.VoiceMissing);
    }

    [Fact]
    public void Say_AClipMade_PlaysIt()
    {
        MakeClips();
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
        MakeClips();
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
        MakeClips();
        _speaker.Start();
        _speaker.Hold(true);
        _speaker.Say(new ClipSaying("confirm_eject", Ended: began => _events.Add($"ended {began}")));

        _speaker.Silence();

        Assert.Equal(["ended False"], _events);
    }

    [Fact]
    public void Say_Text_SpeaksEachSentenceWithItsFiguresInWords()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Mining made 12,400 aUEC. Say again!"));
        Quiet();

        Assert.Equal(["say Mining made twelve thousand four hundred aUEC.", "say Say again!"], _events);
        Assert.NotEmpty(_output.Samples);
    }

    [Fact]
    public void Say_TextWithAnAbbreviation_SplitsItAsWritten_BeforeItsFiguresAreWords()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Mining made No. 12,400 as Sr. Contractor. Say again!"));
        Quiet();

        Assert.Equal(2, _events.Count);
        Assert.Contains("twelve thousand four hundred", _events[0], StringComparison.Ordinal);
        Assert.Equal("say Say again!", _events[1]);
    }

    [Fact]
    public void Say_TextWithAWordNoLexiconHas_SpellsItOut_AndLogsOnlyTheCount()
    {
        _speaker.Start();

        _speaker.Say(new TextSaying("Mining made MARKERWORD."));
        Quiet();

        Assert.Single(_events);
        Assert.DoesNotContain("MARKERWORD", _events[0], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1 words spelled out", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Mining", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Say_TextWithNoVoice_IsShownAsInTheSilentMode_AndTheNoteShows()
    {
        _voice.Present = false;
        _speaker.Start();
        _speaker.NotesChanged += () => _events.Add("notes");

        _speaker.Say(new TextSaying("Mining made twelve."));
        ReadThrough(1);
        Quiet();

        Assert.True(_speaker.VoiceMissing);
        Assert.Equal([new SpokenLine(SpokenKind.Answer, "Mining made twelve.")], _lines);
        Assert.Contains("Showed 1 sentences of Answer text, since the speaking voice is not there", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain(_events, e => e.StartsWith("say", StringComparison.Ordinal));
        Assert.Empty(_output.Samples);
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
        _voice.Loaded = voice => voice.Speaking = sentence =>
        {
            if (sentence == "First one.")
            {
                _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
            }
        };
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
        var playing = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        _voice.Loaded = voice => voice.Speaking = _ =>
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
        playing.Dispose();
        release.Dispose();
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
    public async Task Queue_WorkWaitingAfterItsLines_SaysItFinishedBeforeTheWork()
    {
        _speaker.Finished += () => _events.Add("finished");
        StartWithVoice();
        _speaker.Hold(true);

        _speaker.Say(new ClipSaying("no_focus"));
        var test = _speaker.TestSpeechAsync("First one.", TestContext.Current.CancellationToken);
        _speaker.Hold(false);
        await test.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal(["clip no_focus", "finished", "clip say_again"], _events.Take(3));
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
        _voice.Loaded = voice => voice.Speaking = sentence =>
        {
            if (sentence == "First one.")
            {
                _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
            }
        };
        _speaker.Start();

        _speaker.Say(new TextSaying("First one. Second two.", SpeechPriority.Debrief));
        Quiet();

        Assert.Equal(["say First one.", "clip hydrogen_tight", "say Second two."], _events);
    }

    [Fact]
    public void Answer_LetsNoCalloutInBetweenItsSentences()
    {
        _voice.Loaded = voice => voice.Speaking = sentence =>
        {
            if (sentence == "First one.")
            {
                _speaker.Say(new ClipSaying("hydrogen_tight", SpeechPriority.Callout));
            }
        };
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
        _voice.Loaded = voice => voice.Speaking = sentence =>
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

        // The press came before the sentence's first samples, so it was never shown.
        Assert.Empty(_lines);
        Assert.Equal(2, Log().Split("An answer's text was dropped, since its exchange had ended").Length - 1);
    }

    [Fact]
    public void Hold_InAnAnswerOfAnExchangeNotEnded_SaysItCutAnAnswer()
    {
        using var exchange = new CancellationTokenSource();
        using var cut = new ManualResetEventSlim();
        var pressCut = false;
        _voice.Loaded = voice => voice.Speaking = sentence =>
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
        MakeClips();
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
    public void Voice_IsLoadedAtStart_AndKeptUntilDispose()
    {
        _speaker.Start();
        Assert.True(SpinWait.SpinUntil(() => _voice.Voice is not null, Wait));

        _speaker.Say(new TextSaying("First one."));
        Quiet();
        _time.Advance(TimeSpan.FromHours(1));
        _speaker.Say(new TextSaying("Second two."));
        Quiet();

        Assert.Equal(1, _voice.Loads);
        Assert.False(_voice.Voice!.Disposed);
        Assert.DoesNotContain("The speaking voice was freed", Log(), StringComparison.Ordinal);
        _speaker.Dispose();
        Assert.True(_voice.Voice.Disposed);
    }

    [Fact]
    public void CheckAgain_TheVoicesFilesAppearedAfterTheStart_LoadsItOnce()
    {
        _voice.Present = false;
        _speaker.Start();
        Assert.True(_speaker.VoiceMissing);

        _voice.Present = true;
        _speaker.CheckAgain();
        Assert.True(SpinWait.SpinUntil(() => !_speaker.VoiceMissing, Wait));
        _speaker.CheckAgain();
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        Assert.Equal(1, _voice.Loads);
        Assert.Equal(["say First one."], _events);
    }

    [Fact]
    public void CheckAgain_AVoiceLoaded_IsNeitherFreedNorLoadedAgain()
    {
        _speaker.Start();
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        _speaker.CheckAgain();
        _speaker.CheckAgain();
        _speaker.Say(new TextSaying("Second two."));
        Quiet();

        Assert.Equal(1, _voice.Loads);
        Assert.False(_voice.Voice!.Disposed);
        Assert.DoesNotContain("The speaking voice was freed", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void CheckAgain_ClipsMadeMeanwhile_ArePlayed()
    {
        _speaker.Start();
        _speaker.Say(new ClipSaying("say_again"));
        Quiet();
        Assert.True(_speaker.ClipsMissing);

        MakeClips();
        _speaker.CheckAgain();
        _speaker.Say(new ClipSaying("say_again"));
        Quiet();

        Assert.False(_speaker.ClipsMissing);
        Assert.Equal(["clip say_again"], _events);
        Assert.Contains("The clip say_again played", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void CheckAgain_TheVoicesFilesStillMissing_KeepsTheNoteAndLoadsNothing()
    {
        _voice.Present = false;
        _speaker.Start();

        _speaker.CheckAgain();

        Assert.True(_speaker.VoiceMissing);
        Assert.Equal(0, _voice.Loads);
    }

    [Fact]
    public void CheckAgain_BeforeTheStartOrAfterTheExit_DoesNothing()
    {
        _speaker.CheckAgain();
        Assert.False(_speaker.ClipsMissing);

        _speaker.Start();
        _speaker.Dispose();
        _speaker.CheckAgain();

        Assert.Equal(1, _voice.Loads);
        Assert.DoesNotContain("Checked the clips again", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void Start_WithTheVoiceMissing_LoadsNothing()
    {
        _voice.Present = false;

        _speaker.Start();
        Quiet();

        Assert.Equal(0, _voice.Loads);
    }

    [Fact]
    public void Dispose_FreesTheVoice_SaysNothingMore_AndNoStartFollows()
    {
        _speaker.Start();
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        _speaker.Dispose();
        _speaker.Say(new ClipSaying("no_focus"));
        _speaker.Start();
        _speaker.Dispose();

        Assert.True(_voice.Voice!.Disposed);
        Assert.Equal(1, _voice.Loads);
        Assert.Equal(["say First one."], _events);
    }

    [Fact]
    public void Playback_ThatFails_IsLogged_AndTheQueueGoesOn()
    {
        MakeClips();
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
    public void Voice_ThatFailsToLoadUnexpectedly_IsMissing_AndDisposeStillEnds()
    {
        _voice.Throws = new FormatException("MARKER");
        _speaker.Start();

        _speaker.Say(new TextSaying("First one."));
        ReadThrough(1);
        Quiet();
        _speaker.Dispose();

        Assert.True(_speaker.VoiceMissing);
        Assert.Contains("The speaking voice failed to load: FormatException", Log(), StringComparison.Ordinal);
        Assert.Contains("since the speaking voice is not there", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log(), StringComparison.Ordinal);
    }

    private void StandIn(string clip)
    {
        lock (_events)
        {
            _events.Add($"clip {clip}");
        }

        if (_pressDuringStandIn)
        {
            _speaker.Hold(true);
        }
    }

    // Whether a stand-in's sound is pressed over, as a push-to-talk press during it.
    private volatile bool _pressDuringStandIn;

    [Fact]
    public async Task MakeClipsAsync_WithTheVoiceItHolds_MakesEveryClipWithItsShare()
    {
        StartWithVoice();
        var shares = new List<double>();

        var end = await _speaker.MakeClipsAsync(shares.Add, TestContext.Current.CancellationToken).WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal(SpeakerWorkEnd.Done, end);
        Assert.Empty(new ClipFiles(_folder).Stale());
        Assert.Equal(ClipTable.All.Count, shares.Count);
        Assert.Equal(1, shares[^1]);
        Assert.Equal(1, _voice.Loads);
    }

    [Fact]
    public async Task MakeClipsAsync_Cancelled_StopsAfterTheClipBeingMade()
    {
        using var cancel = new CancellationTokenSource();
        _voice.Loaded = voice => voice.Speaking = _ => cancel.Cancel();
        StartWithVoice();

        var end = await _speaker.MakeClipsAsync(null, cancel.Token).WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal(SpeakerWorkEnd.Cancelled, end);
        Assert.Equal(ClipTable.All.Count - 1, new ClipFiles(_folder).Stale().Count);
    }

    [Fact]
    public async Task MakeClipsAsync_ASayingQueued_PlaysBetweenTwoClips()
    {
        var spoken = 0;
        _voice.Loaded = voice => voice.Speaking = _ =>
        {
            if (Interlocked.Increment(ref spoken) == 1)
            {
                _speaker.Say(new ToneSaying());
            }
        };
        StartWithVoice();

        var end = await _speaker.MakeClipsAsync(null, TestContext.Current.CancellationToken).WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal(SpeakerWorkEnd.Done, end);
        Assert.Contains("The tone played", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestSpeechAsync_PlaysAClipThenSpeaksTheText()
    {
        StartWithVoice();

        var end = await _speaker.TestSpeechAsync("Mining made 12,400 aUEC.", TestContext.Current.CancellationToken).WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal(SpeakerWorkEnd.Done, end);
        Assert.Equal("clip say_again", _events[0]);
        Assert.StartsWith("say ", _events[1], StringComparison.Ordinal);
        Assert.Empty(_lines);
        Assert.NotEmpty(_output.Samples);
    }

    [Fact]
    public async Task TestSpeechAsync_Cancelled_StopsAtOnce()
    {
        MakeClips();
        StartWithVoice();
        _output.Playing.Reset();
        using var cancel = new CancellationTokenSource();

        var test = _speaker.TestSpeechAsync("Mining made 12,400 aUEC.", cancel.Token);
        Assert.True(_output.Draining.Wait(Wait, TestContext.Current.CancellationToken));
        await cancel.CancelAsync();

        Assert.Equal(SpeakerWorkEnd.Cancelled, await test.WaitAsync(Wait, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(_events, e => e.StartsWith("say", StringComparison.Ordinal));
        _output.Playing.Set();
    }

    [Fact]
    public async Task TestSpeechAsync_APressBetweenTheClipAndTheText_SpeaksNothingMore()
    {
        StartWithVoice();

        // No clip is made, so a system sound stands in, which no press can cut: the press comes during it.
        _pressDuringStandIn = true;
        var end = await _speaker.TestSpeechAsync("Mining made 12,400 aUEC.", TestContext.Current.CancellationToken).WaitAsync(Wait, TestContext.Current.CancellationToken);
        _speaker.Hold(false);
        Quiet();

        Assert.Equal(SpeakerWorkEnd.Cancelled, end);
        Assert.DoesNotContain(_events, e => e.StartsWith("say", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TestSpeechAsync_NoVoice_EndsSo()
    {
        _voice.Present = false;
        _speaker.Start();

        var end = await _speaker.TestSpeechAsync("Mining.", TestContext.Current.CancellationToken).WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.False(_speaker.VoiceLoaded);
        Assert.Equal(SpeakerWorkEnd.NoVoice, end);
    }

    [Fact]
    public async Task MakeClipsAsync_BeforeTheStart_EndsStopped()
    {
        var end = await _speaker.MakeClipsAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(SpeakerWorkEnd.Stopped, end);
    }

    [Fact]
    public async Task MakeClipsAsync_TheSpeakerExitsWhileItWaits_EndsStopped()
    {
        StartWithVoice();
        _speaker.Hold(true);
        var making = _speaker.MakeClipsAsync(null, TestContext.Current.CancellationToken);

        _speaker.Dispose();

        Assert.Equal(SpeakerWorkEnd.Stopped, await making.WaitAsync(Wait, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Silent_AtTheStart_LoadsNoVoice_AndShowsNoNoteOfIt()
    {
        _speaker.SetSilent(true);

        _speaker.Start();
        _speaker.CheckAgain();
        Quiet();

        Assert.Equal(0, _voice.Loads);
        Assert.False(_speaker.VoiceLoaded);
        Assert.False(_speaker.VoiceMissing);
    }

    [Fact]
    public void Silent_EachSayingShowsItsLinesForTheirReadingTime_AndPlaysNothing()
    {
        MakeClips();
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
        Assert.Contains("Showed 2 sentences of Answer text", Log(), StringComparison.Ordinal);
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
    public void Silent_SwitchedOffWhileRunning_LoadsTheVoiceOnce()
    {
        var loaded = 0;
        _speaker.Loaded += () => Interlocked.Increment(ref loaded);
        _speaker.SetSilent(true);
        _speaker.Start();
        Quiet();

        // The event is raised after the voice is set, outside the speaker's lock, so the test waits for the event itself.
        _speaker.SetSilent(false);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref loaded) == 1, Wait));
        Assert.True(_speaker.VoiceLoaded);
        _speaker.SetSilent(true);
        _speaker.SetSilent(false);
        _speaker.Say(new TextSaying("First one."));
        Quiet();

        Assert.Equal(1, _voice.Loads);
        Assert.Equal(1, Volatile.Read(ref loaded));
        Assert.Equal(["say First one."], _events);
    }

    [Fact]
    public void Silent_SwitchedOnWhileRunning_ShowsTheNextSaying_AndKeepsTheVoice()
    {
        StartWithVoice();

        _speaker.SetSilent(true);
        _speaker.Say(new TextSaying("First one."));
        ReadThrough(1);
        Quiet();

        Assert.Equal([new SpokenLine(SpokenKind.Answer, "First one.")], _lines);
        Assert.Empty(_events);
        Assert.True(_speaker.VoiceLoaded);
        Assert.False(_voice.Voice!.Disposed);
    }

    [Fact]
    public void Silent_HidesTheNoteOfNoVoice_UntilSwitchedOff()
    {
        _voice.Present = false;
        _speaker.Start();
        var notes = 0;
        _speaker.NotesChanged += () => notes++;

        _speaker.SetSilent(true);
        Assert.False(_speaker.VoiceMissing);
        _speaker.SetSilent(false);

        Assert.True(_speaker.VoiceMissing);
        Assert.Equal(2, notes);
        Assert.Equal(0, _voice.Loads);
    }

    /// <summary>
    /// Waits until the <paramref name="count"/>th line's reading time has begun, checks what it is given, and ends it.
    /// </summary>
    private void ReadThrough(int count, Action? checkBefore = null)
    {
        Assert.True(SpinWait.SpinUntil(() => _time.Dues.Count >= count, Wait));
        checkBefore?.Invoke();
        _time.FireAll();
    }

    /// <summary>
    /// Starts the speaker and waits for its voice to load, to the end of the load: its notes, its log line and
    /// <see cref="Speaker.Loaded"/> come after the voice is set, outside the speaker's lock.
    /// </summary>
    private void StartWithVoice()
    {
        using var loaded = new ManualResetEventSlim();
        void Set() => loaded.Set();
        _speaker.Loaded += Set;
        try
        {
            _speaker.Start();
            Assert.True(loaded.Wait(Wait));
            Assert.True(_speaker.VoiceLoaded);
        }
        finally
        {
            _speaker.Loaded -= Set;
        }
    }

    private void Quiet() => Assert.True(_speaker.WaitUntilQuiet(Wait));

    private string Log() => _logText.ToString();

    private void MakeClips()
    {
        var words = new Lexicon(ClipTable.All.SelectMany(c => c.Words.Split(' ', '.', '?', ',', '!')).Where(w => w.Length > 0));
        using var voice = new FakeSynthesis(words, []);
        new ClipFiles(_folder).Make(voice);
    }
}
