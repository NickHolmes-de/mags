using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>The markers of what Mags says, read as the text streams in (docs/voice-llm.md "The Crew Member", #729).</summary>
public sealed class SayMarksTests
{
    /// <summary>What the markers held, each marker's text joined and ended by "|", from the pieces in order.</summary>
    private static (string Said, SayMarks Marks) Stream(params string[] pieces)
    {
        var marks = new SayMarks();
        List<MarkedPiece> taken = [.. pieces.SelectMany(marks.Take)];
        taken.AddRange(marks.Finish());
        var said = string.Concat(taken.Select(p => p.Text + (p.Closes ? "|" : string.Empty)));
        return (said, marks);
    }

    [Theory]
    [InlineData(new[] { "<say>Home again.</say>" }, "Home again.|")]
    [InlineData(new[] { "<sa", "y>Home again.</s", "ay>" }, "Home again.|")]
    [InlineData(new[] { "<", "s", "a", "y", ">Home", " again.<", "/", "say", ">" }, "Home again.|")]
    [InlineData(new[] { "<SAY>Home again.</Say>" }, "Home again.|")]
    [InlineData(new[] { "<say>Home again. 3 < 4.</say>" }, "Home again. 3 < 4.|")]
    public void Take_ATagSplitAcrossPieces_IsFound(string[] pieces, string said)
    {
        var (got, marks) = Stream(pieces);

        Assert.Equal(said, got);
        Assert.True(marks.Opened);
        Assert.Equal(string.Empty, marks.Outside);
    }

    [Fact]
    public void Take_TextOutsideTheMarkers_IsKeptApart_AndNeverGiven()
    {
        var (got, marks) = Stream("The player wants an opinion. <say>The Cutlass", ", every time.</say> No query needed.");

        Assert.Equal("The Cutlass, every time.|", got);
        Assert.Equal("The player wants an opinion. No query needed.", marks.Outside);
    }

    [Fact]
    public void Take_SeveralMarkers_AreGivenInOrder_EachWithItsClose()
    {
        var (got, marks) = Stream("<say>Home again.</say> Thinking. <say>Kettle's on</say>");

        Assert.Equal("Home again.|Kettle's on|", got);
        Assert.Equal("Thinking.", marks.Outside);
    }

    [Theory]
    [InlineData(new[] { "<say>Home again. Kettle's" }, "Home again. Kettle's|")]
    [InlineData(new[] { "<say>Home again. </s" }, "Home again. |")]
    public void Finish_AnUnclosedMarker_IsGivenToTheEnd(string[] pieces, string said)
    {
        Assert.Equal(said, Stream(pieces).Said);
    }

    [Fact]
    public void Take_NoMarker_GivesNothing_AndKeepsAllOutside()
    {
        var (got, marks) = Stream("Home again. ", "Kettle's on.");

        Assert.Equal(string.Empty, got);
        Assert.False(marks.Opened);
        Assert.Equal("Home again. Kettle's on.", marks.Outside);
    }

    [Fact]
    public void Take_AStrayTag_IsDropped()
    {
        Assert.Equal("Home again. Kettle's on.|", Stream("</say><say>Home again. <say>Kettle's on.</say></say>").Said);
    }

    [Fact]
    public void Read_AMarkedText_GivesEachMarkersText_AndWhatWasOutside()
    {
        var read = SayMarks.Read("Plan. <say> Home again. </say><say> </say><say>Kettle's on.</say>");

        Assert.Equal(["Home again.", "Kettle's on."], read.Said);
        Assert.True(read.Marked);
        Assert.True(read.HeldOutside);
        Assert.Equal("Plan.", read.Outside);
    }

    [Fact]
    public void Read_AnUnmarkedText_GivesItWhole_WithNothingOutside()
    {
        var read = SayMarks.Read(" Home again. ");

        Assert.Equal(["Home again."], read.Said);
        Assert.False(read.Marked);
        Assert.False(read.HeldOutside);
    }

    [Fact]
    public void Read_AnUnmarkedTextWithAStrayClose_GivesItWithoutTheTag()
    {
        var read = SayMarks.Read("You made 12,400 aUEC.</say>\nThat is 20,700 an hour.");

        Assert.Equal(["You made 12,400 aUEC. That is 20,700 an hour."], read.Said);
        Assert.False(read.Marked);
    }

    [Theory]
    [InlineData("Home again", "Home again.")]
    [InlineData("Home again.", "Home again.")]
    [InlineData("Home again…", "Home again…")]
    [InlineData("\"Home again,\" he said?", "\"Home again,\" he said?")]
    [InlineData("Home again (for now)", "Home again (for now)")]
    [InlineData("", "")]
    public void Ended_AddsAStopOnlyWhereTheTextEndsWithNone(string text, string ended) =>
        Assert.Equal(ended, SayMarks.Ended(text));

    [Fact]
    public void Read_OnlyMarkupOutside_HoldsNothingBack()
    {
        Assert.False(SayMarks.Read("**<say>Home again.</say>**\n").HeldOutside);
    }
}
