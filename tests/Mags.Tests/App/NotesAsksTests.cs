using Mags.App;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.Tests.App;

/// <summary>The settings window's Notes page, against a notes' file of its own.</summary>
public sealed class NotesAsksTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("mags-notes-asks-");
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly List<AppMessage.MagsNotes> _sent = [];
    private readonly List<Action> _posted = [];
    private readonly NotesFile _notes;
    private readonly NotesAsks _asks;

    public NotesAsksTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _notes = new NotesFile(Path.Combine(_folder.FullName, NotesFile.FileName), _log, _ => { });
        _asks = new NotesAsks(_notes, _posted.Add, message => _sent.Add(Assert.IsType<AppMessage.MagsNotes>(message)), _log);
    }

    public void Dispose()
    {
        _asks.Dispose();
        _log.Dispose();
        _logText.Dispose();
        _folder.Delete(recursive: true);
    }

    /// <summary>Waits for the work, then runs what it posted, as the app's loop would.</summary>
    private async Task WorkedAsync()
    {
        await _asks.Working;
        foreach (var posted in _posted.ToArray())
        {
            posted();
        }

        _posted.Clear();
    }

    private void Keep(params string[] notes)
    {
        foreach (var note in notes)
        {
            _notes.Keep(note, null);
        }
    }

    [Fact]
    public async Task List_SendsTheNotesInOrder_WithNoErasure()
    {
        Keep("Hates hauling.", "Flies the Cutlass.");

        _asks.List();
        await WorkedAsync();

        var sent = Assert.Single(_sent);
        Assert.Equal(["Hates hauling.", "Flies the Cutlass."], sent.Kept);
        Assert.Null(sent.Erasure);
    }

    [Fact]
    public async Task Erase_TheNoteShown_ErasesIt_AndSendsTheRest()
    {
        Keep("Hates hauling.", "Flies the Cutlass.");

        _asks.Erase(0, "Hates hauling.");
        await WorkedAsync();

        var sent = Assert.Single(_sent);
        Assert.Equal(["Flies the Cutlass."], sent.Kept);
        Assert.Equal(NoteErasure.Erased, sent.Erasure);
        Assert.Equal(["Flies the Cutlass."], _notes.Read());
        Assert.Contains("A note was erased from the settings window", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hauling", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Erase_ANoteSinceChanged_ErasesNothing_AndSaysSo()
    {
        Keep("Hates hauling.", "Flies the Cutlass.");

        _asks.Erase(1, "Swears at Yela.");
        await WorkedAsync();

        var sent = Assert.Single(_sent);
        Assert.Equal(["Hates hauling.", "Flies the Cutlass."], sent.Kept);
        Assert.Equal(NoteErasure.Changed, sent.Erasure);
    }

    [Theory]
    [InlineData(-1, "Hates hauling.")]
    [InlineData(NoteBounds.MostNotes, "Hates hauling.")]
    [InlineData(0, "")]
    public async Task Erase_OutsideTheBounds_IsRefused_AndTheNotesAreSentAgain(int index, string note)
    {
        Keep("Hates hauling.");

        _asks.Erase(index, note);
        await WorkedAsync();

        var sent = Assert.Single(_sent);
        Assert.Equal(["Hates hauling."], sent.Kept);
        Assert.Equal(NoteErasure.Changed, sent.Erasure);
        Assert.Contains("A note's erasing was refused", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Erase_ALongerNote_IsRefused()
    {
        Keep("Hates hauling.");

        _asks.Erase(0, new string('x', NoteBounds.Longest + 1));
        await WorkedAsync();

        Assert.Equal(NoteErasure.Changed, Assert.Single(_sent).Erasure);
        Assert.Single(_notes.Read());
    }

    [Fact]
    public async Task EraseAll_ErasesEveryNote()
    {
        Keep("Hates hauling.", "Flies the Cutlass.");

        _asks.EraseAll();
        await WorkedAsync();

        var sent = Assert.Single(_sent);
        Assert.Empty(sent.Kept);
        Assert.Equal(NoteErasure.Erased, sent.Erasure);
        Assert.Empty(_notes.Read());
    }

    [Fact]
    public async Task Stop_DoesNothingMore()
    {
        Keep("Hates hauling.");

        _asks.Stop();
        _asks.EraseAll();
        await WorkedAsync();

        Assert.Empty(_sent);
        Assert.Single(_notes.Read());
    }
}
