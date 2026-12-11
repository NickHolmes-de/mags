using Mags.GameData.Extraction;
using Mags.Text;

namespace Mags.Tests.GameData.Extraction;

/// <summary>The game's text about a ship or a faction as the store keeps it, against made-up texts (DEV-7).</summary>
public sealed class VerseTextTests
{
    [Fact]
    public void Kept_TheSentencesThatHoldADigit_AreLeftOutBeforeTheCap()
    {
        var kept = new string('a', 200) + ".";
        var text = $"Founded in 2900. {kept} The #1 courier. {new string('b', 150)}. More.";

        // Left out first, the long text's first 300 characters keep only its first sentence without a digit.
        Assert.Equal(kept, VerseText.Kept(text));
        Assert.True(kept.Length <= GameText.LongestDescription);
    }

    [Fact]
    public void Kept_ALineWithNoStop_IsASentenceOfItsOwn() =>
        Assert.Equal("A nimble starter ship. It handles well.", VerseText.Kept(@"Crew: 1-2\nA nimble starter ship. It handles well."));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Founded in 2900. Founded in 2901.")]
    public void Kept_NothingLeft_IsNull(string? text) =>
        Assert.Null(VerseText.Kept(text));

    [Theory]
    [InlineData(@"Manufacturer: MISC\nFocus: Light Mining\n\nA mining ship.", "A mining ship.")]
    [InlineData(@"Manufacturer: Tumbril Land Systems \nFocus: Racing\n\nA fast buggy.", "A fast buggy.")]
    [InlineData("A ship with no headings.", "A ship with no headings.")]
    [InlineData(@"Manufacturer: MISC\nFocus: Light Mining", null)]
    [InlineData(null, null)]
    public void Ship_LosesTheMakerAndFocusLines(string? text, string? kept) =>
        Assert.Equal(kept, VerseText.Ship(text));

    [Fact]
    public void Ship_AWordOfItsOwnName_HoldsNoFigure_ButAnotherDigitStill()
    {
        const string Text = "The 400i is a touring ship. Built in 2947, it sold well. Its maker calls the (400i) a classic. The 400i’s cabin is roomy.";

        Assert.Equal("The 400i is a touring ship. Its maker calls the (400i) a classic. The 400i’s cabin is roomy.", VerseText.Ship(Text, "Origin 400i"));
        Assert.Null(VerseText.Ship("The 400i is a touring ship.", "Origin 300i"));
    }
}
