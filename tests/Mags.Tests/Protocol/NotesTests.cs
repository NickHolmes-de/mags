using Mags.Protocol;
using Mags.Voice.Llm;

namespace Mags.Tests.Protocol;

/// <summary>The bounds of Mags's notes as they cross the pipe, which are the notes' own rules.</summary>
public sealed class NotesTests
{
    [Fact]
    public void NoteBounds_AreTheNotesOwnRules()
    {
        Assert.Equal(NoteRules.MostNotes, NoteBounds.MostNotes);
        Assert.Equal(NoteRules.Longest, NoteBounds.Longest);
    }

    [Theory]
    [InlineData(0, "Hates hauling.", true)]
    [InlineData(NoteBounds.MostNotes - 1, "Hates hauling.", true)]
    [InlineData(NoteBounds.MostNotes, "Hates hauling.", false)]
    [InlineData(-1, "Hates hauling.", false)]
    [InlineData(0, "", false)]
    [InlineData(0, null, false)]
    public void Holds_ThePlaceAndTheText_AreWithinTheBounds(int index, string? note, bool holds) =>
        Assert.Equal(holds, NoteBounds.Holds(index, note));

    [Fact]
    public void Holds_TheLongestNote_AndNoLonger()
    {
        Assert.True(NoteBounds.Holds(0, new string('x', NoteBounds.Longest)));
        Assert.False(NoteBounds.Holds(0, new string('x', NoteBounds.Longest + 1)));
    }

    [Fact]
    public void ToString_NamesNoNote()
    {
        Assert.DoesNotContain("hauling", new UiMessage.EraseNote(0, "Hates hauling.").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hauling", new AppMessage.MagsNotes(["Hates hauling."], null).ToString(), StringComparison.Ordinal);
    }
}
