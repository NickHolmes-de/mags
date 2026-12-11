using Mags.Voice.Phrases;

namespace Mags.Tests.Voice;

public sealed class HeardNamesTests
{
    [Theory]
    [InlineData("How much did the Cutlass Black make this week?", "Cutlass Black")]
    [InlineData("how much did the cutlass-black make", "Cutlass Black")]
    [InlineData("Tell me about MicroTech.", "microTech")]
    [InlineData("Cutlass Black.", "Cutlass Black")]
    public void Holds_TheNamesWordsInARun_True(string text, string name) => Assert.True(HeardNames.Holds(text, name));

    [Theory]
    [InlineData("How much did the Cutlass make?", "Cutlass Black")]
    [InlineData("How much did the cutlass and black make?", "Cutlass Black")]
    [InlineData("How far is it to Area 18?", "Area18")]
    [InlineData("Tell me about Hurstonia.", "Hurston")]
    [InlineData("Tell me about Hurston.", "")]
    public void Holds_NotAsSpelt_False(string text, string name) => Assert.False(HeardNames.Holds(text, name));

    [Theory]
    [InlineData("Gear down, please.", "deploy landing gear")]
    [InlineData("Confirmed.", "confirm")]
    [InlineData("Be quiet.", "mute callouts")]
    public void Phrase_OneCommandOrAWholePhrase_ThePhrase(string text, string phrase) => Assert.Equal(phrase, HeardNames.Phrase(text));

    [Theory]
    [InlineData("Gear down and lights on.")]
    [InlineData("How much did the Cutlass make?")]
    [InlineData("")]
    public void Phrase_SeveralCommandsOrNone_Null(string text) => Assert.Null(HeardNames.Phrase(text));
}
