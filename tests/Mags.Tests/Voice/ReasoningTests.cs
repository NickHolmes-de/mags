using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

public sealed class ReasoningTests
{
    [Theory]
    [InlineData("This is an opinion question, so I can answer from my own experience without querying, though I'll keep any figures out of it.")]
    [InlineData("This is a matter of opinion, so no query is needed.")]
    [InlineData("No queries needed here.")]
    [InlineData("I queried the books already.")]
    [InlineData("The player is checking the mic.")]
    [InlineData("The player's asking who I am.")]
    [InlineData("THE PLAYER wants an opinion.")]
    [InlineData("I'll keep it short and in character.")]
    [InlineData("Keeping it in-character, then.")]
    [InlineData("The moment is in port, easy, so up to five sentences with a wry clause welcome.")]
    public void Is_ASentenceNamingAQueryThePlayerOrTheRules_IsReasoning(string sentence) =>
        Assert.True(Reasoning.Is(sentence));

    [Theory]
    [InlineData("No query needed for an opinion like that.")]
    [InlineData("Nothing needs querying for that, so I'll leave the books alone.")]
    public void IsLater_ASentenceNamingAQuery_IsReasoning(string sentence) =>
        Assert.True(Reasoning.IsLater(sentence));

    [Theory]
    [InlineData("Ships and their parts, how the player and the crew are holding up, and the fuel and the money all come through me too.")]
    [InlineData("Raiding a hauler that size is not in character for them.")]
    [InlineData("The query found 41,000 aUEC.")]
    [InlineData("Want me to query the books on what it's earned you?")]
    [InlineData("I'd not say it kindly, but I'd not lie about it either.")]
    public void IsLater_ASentenceNamingThePlayerOrTheRulesOrAFigureOrAsking_IsNotReasoning(string sentence) =>
        Assert.False(Reasoning.IsLater(sentence));

    [Theory]
    [InlineData("The Cutlass, every time.")]
    [InlineData("The query found 41,000 aUEC.")]
    [InlineData("The players at Lorville pay well.")]
    [InlineData("Queryville is not on my charts.")]
    [InlineData("A player piano, now that's a thing.")]
    [InlineData("")]
    public void Is_ASentenceWithAFigureOrNoneOfTheWords_IsNotReasoning(string sentence) =>
        Assert.False(Reasoning.Is(sentence));

    [Fact]
    public void At_GivesEachSentenceOfReasoning_AndTheFirstLabel()
    {
        var opening = Reasoning.At("Mags here. The player wants an opinion. No query is needed. Mags: The Cutlass, every time. No query for that.");

        Assert.Equal("Mags here.", opening.Label);
        Assert.Equal(["The player wants an opinion.", "No query is needed.", "No query for that."], opening.Held);
    }

    [Fact]
    public void At_ALabelAfterTheReasoning_IsFound()
    {
        var opening = Reasoning.At("This is opinion, so no query is needed. **Mags:** The Cutlass, every time.");

        Assert.Equal("Mags:", opening.Label);
        Assert.Equal(["This is opinion, so no query is needed."], opening.Held);
    }

    [Fact]
    public void At_GivesTheLaterReasoning_ButNotALaterSentenceNamingThePlayer()
    {
        var opening = Reasoning.At("Testing, testing. Nothing needs querying for that. I know how the player is holding up.");

        Assert.Equal(["Nothing needs querying for that."], opening.Held);
    }

    [Theory]
    [InlineData("The ship is \"Cutlass Black\" per the line \"Aboard\".")]
    [InlineData("But the session says a Cutlass Black was lost in combat this session, which is odd given they're aboard it now; still, the ship they sit in is named as Cutlass Black.")]
    [InlineData("Cutlass Black, every time.")]
    public void IsPreamble_ASentenceSpeakingNoWordToThePlayer_IsThePreamble(string sentence) =>
        Assert.True(Reasoning.IsPreamble(sentence));

    [Theory]
    [InlineData("You're in a Cutlass Black, and she's sound.")]
    [InlineData("Your Cutlass is sound.")]
    [InlineData("It's the Cutlass Black, Captain.")]
    [InlineData("Yer in the Cutlass.")]
    [InlineData("Cutlass Black, every time, la.")]
    [InlineData("Sound ship, boss.")]
    [InlineData("She's sound, our kid.")]
    [InlineData("The Cutlass made 41,000 aUEC.")]
    public void IsPreamble_ASentenceToThePlayerOrWithAFigure_IsNotThePreamble(string sentence) =>
        Assert.False(Reasoning.IsPreamble(sentence));

    [Fact]
    public void At_AfterThreeSentencesHeldAtTheOpening_HoldsEachUpToOneSpeakingToThePlayer()
    {
        var opening = Reasoning.At(
            "The player asks what ship. No query needed. I'll keep it in character. The ship is \"Cutlass Black\" per the line \"Aboard\". "
            + "Still, the ship they sit in is named as Cutlass Black. You're in a Cutlass Black. She's sound.");

        Assert.Equal(
            [
                "The player asks what ship.", "No query needed.", "I'll keep it in character.",
                "The ship is \"Cutlass Black\" per the line \"Aboard\".", "Still, the ship they sit in is named as Cutlass Black.",
            ],
            opening.Held);
    }

    [Fact]
    public void At_AfterTwoSentencesHeldAtTheOpening_SpeaksTheNextWhetherOrNotToThePlayer()
    {
        var opening = Reasoning.At("Asked what I do, I'd answer without querying. Let me keep it in character. I keep the books.");

        Assert.Equal(["Asked what I do, I'd answer without querying.", "Let me keep it in character."], opening.Held);
    }

    [Fact]
    public void At_ATextWithNoReasoning_GivesNone()
    {
        var opening = Reasoning.At("The Cutlass, every time. Mags: dead sound, that one.");

        Assert.Null(opening.Label);
        Assert.Empty(opening.Held);
    }
}
