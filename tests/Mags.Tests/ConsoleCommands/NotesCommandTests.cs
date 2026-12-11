using Mags.App;
using Mags.ConsoleCommands;
using Mags.Logging;

namespace Mags.Tests.ConsoleCommands;

/// <summary><c>mags notes list</c> and <c>notes erase</c> (docs/app-commands.md).</summary>
public sealed class NotesCommandTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("mags-notes-command-");
    private readonly StringWriter _output = new();
    private readonly AppLog _log;
    private readonly NotesFile _notes;

    public NotesCommandTests()
    {
        _log = new AppLog(TextWriter.Null, TimeProvider.System, profile: null);
        _notes = new NotesFile(Path.Combine(_folder.FullName, NotesFile.FileName), _log, _ => { });
    }

    public void Dispose()
    {
        _output.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public void List_NoNotes_SaysSo()
    {
        Assert.Equal(0, NotesCommand.List(_notes, _output));
        Assert.Equal("Mags keeps no notes on you." + Environment.NewLine, _output.ToString());
    }

    [Fact]
    public void List_PrintsEachNoteAfterItsLetter_Cleaned()
    {
        _notes.Keep("Hates hauling.", null);
        _notes.Keep("Swears at ‮Yela.", null);

        Assert.Equal(0, NotesCommand.List(_notes, _output));

        Assert.Equal($"(a) Hates hauling.{Environment.NewLine}(b) Swears at Yela.{Environment.NewLine}", _output.ToString());
    }

    [Fact]
    public void Erase_ALetter_ErasesThatNote()
    {
        _notes.Keep("Hates hauling.", null);
        _notes.Keep("Flies the Cutlass.", null);

        Assert.Equal(0, NotesCommand.Erase("a", _notes, _output));

        Assert.Equal(["Flies the Cutlass."], _notes.Read());
    }

    [Fact]
    public void Erase_ALetterWithNoNote_ExitsTwo()
    {
        _notes.Keep("Hates hauling.", null);

        Assert.Equal(2, NotesCommand.Erase("c", _notes, _output));
        Assert.Single(_notes.Read());
    }

    [Fact]
    public void Erase_All_ErasesEveryNote()
    {
        _notes.Keep("Hates hauling.", null);
        _notes.Keep("Flies the Cutlass.", null);

        Assert.Equal(0, NotesCommand.Erase(NotesCommand.All, _notes, _output));

        Assert.Empty(_notes.Read());
    }

    [Theory]
    [InlineData("notes", "erase", "k")]
    [InlineData("notes", "erase")]
    public async Task Invoke_AWrongLetter_ExitsTwo(params string[] args)
    {
        using var error = new StringWriter();
        Assert.Equal(2, await AppCommands.InvokeAsync(args, TextWriter.Null, error));
    }
}
