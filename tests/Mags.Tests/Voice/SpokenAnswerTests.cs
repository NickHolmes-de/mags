using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

/// <summary>
/// An answer's text as it streams in, spoken only where a marker holds it, or whole once the response ends when it has
/// none (docs/voice-llm.md "The Crew Member", #729).
/// </summary>
public sealed class SpokenAnswerTests
{
    private readonly List<string> _said = [];

    private SpokenAnswer Answer(bool speakAsItComes = true) =>
        new(s => _said.Add(Assert.IsType<TextSaying>(s.Value).Text), speakAsItComes, CancellationToken.None);

    [Fact]
    public void Take_InTheLastRound_SpeaksEachMarkedSentenceAsItComes()
    {
        var answer = Answer();

        answer.Take("I'll answer briefly. <sa");
        Assert.Empty(_said);
        answer.Take("y>Mining made 41,000 aUEC. That is");
        Assert.Equal(["Mining made 41,000 aUEC."], _said);
        answer.Take(" 16,400 an hour.</say>");
        Assert.Equal(["Mining made 41,000 aUEC.", "That is 16,400 an hour."], _said);

        answer.Finish();
        Assert.Equal(2, answer.Sentences);
        Assert.True(answer.Marked);
        Assert.True(answer.HeldOutside);
    }

    [Fact]
    public void Take_InTheLastRound_HoldsAnUnmarkedAnswerUntilTheEnd_AndSpeaksItThroughTheWordRules()
    {
        var answer = Answer();

        answer.Take("This is opinion, so no query is needed. ");
        answer.Take("The Cutlass, every time. She's sound.");
        Assert.Empty(_said);

        answer.Finish();
        Assert.Equal(["The Cutlass, every time.", "She's sound."], _said);
        Assert.False(answer.Marked);
        Assert.False(answer.HeldOutside);
        Assert.Equal(1, answer.HeldBack);
    }

    [Fact]
    public void Take_InAnEarlierRound_HoldsTheMarkedSentencesUntilTheEnd()
    {
        var answer = Answer(speakAsItComes: false);

        answer.Take("<say>Mining made 41,000 aUEC.</say>");
        Assert.Empty(_said);

        answer.Finish();
        Assert.Equal(["Mining made 41,000 aUEC."], _said);
    }

    [Theory]
    [InlineData(new[] { "<say>Home again</say><say>Kettle's on</say>" }, new[] { "Home again", "Kettle's on" })]
    [InlineData(new[] { "Plan: keep it short. <say>Loud and clear.</say> Done.", " <say>Over.</say>" }, new[] { "Loud and clear.", "Over." })]
    [InlineData(new[] { "<say>Loud and clear. We was in Pyro once, and" }, new[] { "Loud and clear.", "We was in Pyro once, and" })]
    [InlineData(new[] { "<say>Mags: Loud and clear. No query needed for that.</say>" }, new[] { "Loud and clear." })]
    [InlineData(new[] { "<say>No. ", "3 is the pad.</say>" }, new[] { "No. 3 is the pad." })]
    public void Finish_SpeaksOnlyWhatTheMarkersHold_EachCloseEndingASentence(string[] pieces, string[] sentences)
    {
        var answer = Answer();
        foreach (var piece in pieces)
        {
            answer.Take(piece);
        }

        answer.Finish();

        Assert.Equal(sentences, _said);
    }

    [Theory]
    [InlineData("Mining made 41,000 aUEC.</s", "ay> That's mining.")]
    [InlineData("Mining made 41,000 aUEC. That's mining.</sa", "")]
    public void Finish_AnUnmarkedAnswer_NeverSpeaksAStrayTag(string first, string second)
    {
        var answer = Answer();
        answer.Take(first);
        answer.Take(second);

        answer.Finish();

        Assert.Equal(["Mining made 41,000 aUEC.", "That's mining."], _said);
        Assert.False(answer.Marked);
    }

    [Fact]
    public void Finish_OnlyTextOutsideAMarker_SpeaksNothing()
    {
        var answer = Answer();
        answer.Take("The player wants an opinion. <say> </say>");

        answer.Finish();

        Assert.Empty(_said);
        Assert.Equal(0, answer.Sentences);
        Assert.True(answer.HeldOutside);
    }
}
