using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>The player's words held for a follow-up (DATA-31): at most two, and dropped after five quiet minutes.</summary>
public sealed class FollowUpsTests : IDisposable
{
    private readonly TimerTime _time = new();
    private readonly FollowUps _followUps;

    public FollowUpsTests() => _followUps = new FollowUps(_time);

    public void Dispose() => _followUps.Dispose();

    [Fact]
    public void Ended_Answered_HoldsTheLastTwo_OldestFirst()
    {
        _followUps.Ended("one", answered: true);
        _followUps.Ended("two", answered: true);
        _followUps.Ended("three", answered: true);

        Assert.Equal(["two", "three"], _followUps.Earlier());
    }

    [Fact]
    public void Ended_NotAnswered_HoldsNothingNew_AndStartsTheFiveMinutesAgain()
    {
        _followUps.Ended("one", answered: true);
        _time.Advance(TimeSpan.FromMinutes(4));

        _followUps.Ended("two", answered: false);
        _time.Advance(TimeSpan.FromMinutes(4));

        Assert.Equal(["one"], _followUps.Earlier());
        Assert.Equal([FollowUps.Quiet, FollowUps.Quiet], _time.Dues);
        Assert.Equal(1, _time.Pending);
    }

    [Fact]
    public void Ended_NotAnswered_WithNothingHeld_StartsNoTimer()
    {
        _followUps.Ended("one", answered: false);

        Assert.Empty(_followUps.Earlier());
        Assert.Empty(_time.Dues);
    }

    [Fact]
    public void Earlier_FiveMinutesAfterTheLastEnding_IsEmpty_EvenBeforeTheTimerFires()
    {
        _followUps.Ended("one", answered: true);
        _time.Advance(FollowUps.Quiet);

        Assert.Empty(_followUps.Earlier());
    }

    [Fact]
    public void Forget_DropsTheWordsAndTheAnswer_AndHoldsNoneAfter()
    {
        _followUps.Ended("one", answered: true, "Which one?");

        _followUps.Forget();
        _followUps.Ended("two", answered: true, "Which two?");

        Assert.Empty(_followUps.Earlier());
        Assert.Null(_followUps.LastAnswer());
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Ended_Answered_HoldsOnlyTheLastAnswer_AndOneWithNoneDropsTheAnswerBefore()
    {
        _followUps.Ended("one", answered: true, "Which one?");
        _followUps.Ended("two", answered: true, "Which two?");
        Assert.Equal("Which two?", _followUps.LastAnswer());

        _followUps.Ended("three", answered: true);

        Assert.Null(_followUps.LastAnswer());
        Assert.Equal(["two", "three"], _followUps.Earlier());
    }

    [Fact]
    public void MovedOn_DropsTheLastAnswer_AndKeepsTheWords()
    {
        _followUps.Ended("one", answered: true, "Want the gear down?");

        _followUps.MovedOn();

        Assert.Null(_followUps.Held().Answer);
        Assert.Equal(["one"], _followUps.Held().Words);
    }

    [Fact]
    public void Held_GivesTheWordsAndTheAnswerTogether_AndNothingAfterFiveQuietMinutes()
    {
        _followUps.Ended("one", answered: true, "Which one?");
        var held = _followUps.Held();
        Assert.Equal(["one"], held.Words);
        Assert.Equal("Which one?", held.Answer);

        _time.Advance(FollowUps.Quiet);

        Assert.Empty(_followUps.Held().Words);
        Assert.Null(_followUps.Held().Answer);
    }

    [Fact]
    public void Ended_NotAnswered_KeepsTheLastAnswer()
    {
        _followUps.Ended("one", answered: true, "Which one?");

        _followUps.Ended("two", answered: false, "Not this.");

        Assert.Equal("Which one?", _followUps.LastAnswer());
    }

    [Fact]
    public void LastAnswer_FiveMinutesAfterTheLastEnding_IsNull_AndTheTimerDropsIt()
    {
        _followUps.Ended("one", answered: true, "Which one?");
        _time.Advance(FollowUps.Quiet);

        Assert.Null(_followUps.LastAnswer());

        _followUps.Ended("two", answered: true, "Which two?");
        _time.FireAll();

        Assert.Null(_followUps.LastAnswer());
        Assert.Empty(_followUps.Earlier());
    }

    [Fact]
    public void Remarked_ReplacesTheAnswer_AsUnasked_AddsNoWords_AndStartsTheFiveMinutes()
    {
        _followUps.Ended("one", answered: true, "Which one?");

        _followUps.Remarked("Fancy a bevvy, la?");

        var held = _followUps.Held();
        Assert.Equal(("Fancy a bevvy, la?", true), (held.Answer, held.Unasked));
        Assert.Equal(["one"], held.Words);
        Assert.Equal([FollowUps.Quiet, FollowUps.Quiet], _time.Dues);
        Assert.Equal(1, _time.Pending);
    }

    [Fact]
    public void Remarked_WithNothingElseHeld_IsDroppedAfterFiveQuietMinutes_AndByTheTimer()
    {
        _followUps.Remarked("Fancy a bevvy, la?");
        Assert.True(_followUps.Held().Unasked);
        _time.Advance(FollowUps.Quiet);

        Assert.Null(_followUps.LastAnswer());

        _followUps.Remarked("Home again.");
        _time.FireAll();

        Assert.Null(_followUps.LastAnswer());
        Assert.False(_followUps.Held().Unasked);
    }

    [Fact]
    public void Ended_Answered_AfterARemark_HoldsTheAnswerAsAsked()
    {
        _followUps.Remarked("Fancy a bevvy, la?");

        _followUps.Ended("go on then", answered: true, "Sound.");

        Assert.Equal("Sound.", _followUps.Held().Answer);
        Assert.False(_followUps.Held().Unasked);
    }

    [Fact]
    public void Remarked_AfterForget_HoldsNothing()
    {
        _followUps.Forget();

        _followUps.Remarked("Home again.");

        Assert.Null(_followUps.LastAnswer());
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Ended_ALongAnswer_HoldsItsEnd_NeverHalfASurrogatePair()
    {
        var question = " Which ship?";
        _followUps.Ended("one", answered: true, new string('a', 2000) + question);
        Assert.Equal(FollowUps.LongestAnswer, _followUps.LastAnswer()!.Length);
        Assert.EndsWith(question, _followUps.LastAnswer(), StringComparison.Ordinal);

        var tail = new string('b', FollowUps.LongestAnswer - 1);
        _followUps.Ended("two", answered: true, "a\U0001F680" + tail);

        Assert.Equal(tail, _followUps.LastAnswer());
    }
}
