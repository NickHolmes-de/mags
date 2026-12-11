using Mags.App;
using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>
/// <c>notes.json</c> (docs/crew-member-store.md "Mags's Notes", DATA-32): capped at ten, rewritten whole so that an
/// erased note is gone from the file, read again when another process changed it, and a file not notes left as it is.
/// </summary>
public sealed class NotesFileTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("mags-notes-");
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;

    public NotesFileTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
    }

    public void Dispose()
    {
        _logText.Dispose();
        _folder.Delete(recursive: true);
    }

    private string FilePath => Path.Combine(_folder.FullName, NotesFile.FileName);

    private NotesFile Notes() => new(FilePath, _log, _ => { });

    [Fact]
    public void Read_NoFile_IsNoNotes() => Assert.Empty(Notes().Read());

    [Fact]
    public void Keep_AddsInOrder_AndAnotherReaderSeesThem()
    {
        var notes = Notes();

        Assert.Equal(NoteOutcome.Kept, notes.Keep("Hates hauling.", null));
        Assert.Equal(NoteOutcome.Kept, notes.Keep("Flies the Cutlass.", null));

        Assert.Equal(["Hates hauling.", "Flies the Cutlass."], notes.Read());
        Assert.Equal(["Hates hauling.", "Flies the Cutlass."], Notes().Read());
    }

    [Fact]
    public void Keep_TheEleventh_IsRefusedAsFull_UnlessItReplacesOne()
    {
        var notes = Notes();
        for (var i = 0; i < NoteRules.MostNotes; i++)
        {
            Assert.Equal(NoteOutcome.Kept, notes.Keep($"Note {NoteRules.Letters[i]}.", null));
        }

        Assert.Equal(NoteOutcome.Full, notes.Keep("One more.", null));
        Assert.Equal(NoteOutcome.Replaced, notes.Keep("In place of the third.", 2));

        var read = Notes().Read();
        Assert.Equal(NoteRules.MostNotes, read.Count);
        Assert.Equal("In place of the third.", read[2]);
        Assert.DoesNotContain("One more.", read);
    }

    [Fact]
    public void Keep_ReplacingANoteThereIsNot_IsRefused_AndWritesNothing()
    {
        var notes = Notes();
        notes.Keep("Hates hauling.", null);

        Assert.Equal(NoteOutcome.NoSuchNote, notes.Keep("Loves bounties.", 1));

        Assert.Equal(["Hates hauling."], Notes().Read());
    }

    [Fact]
    public void Erase_TakesTheNoteOutOfTheFile_AndTheOthersMoveUp()
    {
        var notes = Notes();
        notes.Keep("Hates hauling.", null);
        notes.Keep("MARKERERASED flies the Cutlass.", null);
        notes.Keep("Swears at Yela.", null);

        Assert.True(Notes().Erase(1));

        Assert.Equal(["Hates hauling.", "Swears at Yela."], notes.Read());
        Assert.DoesNotContain("MARKERERASED", File.ReadAllText(FilePath), StringComparison.Ordinal);
        Assert.False(notes.Erase(5));
    }

    [Fact]
    public void Erase_ANoteThatNowReadsOtherwise_ErasesNothing()
    {
        var notes = Notes();
        notes.Keep("Hates hauling.", null);
        notes.Keep("Flies the Cutlass.", null);

        // The page showed the second note, and another process erased the first since.
        Assert.True(Notes().Erase(0));
        Assert.False(notes.Erase(1, "Flies the Cutlass."));
        Assert.False(notes.Erase(0, "Hates hauling."));

        Assert.Equal(["Flies the Cutlass."], Notes().Read());
        Assert.True(notes.Erase(0, "Flies the Cutlass."));
        Assert.Empty(Notes().Read());
    }

    [Fact]
    public void EraseAll_DeletesTheFile_AndAnotherInstanceReadsNone()
    {
        var notes = Notes();
        notes.Keep("Hates hauling.", null);
        Assert.Single(notes.Read());

        Assert.True(Notes().EraseAll());

        Assert.False(File.Exists(FilePath));
        Assert.Empty(notes.Read());
    }

    [Fact]
    public void Read_KeepsOnlyNotesTheRulesAllow_TheFirstTen()
    {
        var many = Enumerable.Range(0, 12).Select(i => $"\"Note {NoteRules.Letters[i % 10]}{(i < 10 ? string.Empty : " again")}.\"");
        File.WriteAllText(FilePath, $$"""{"notes": ["Lost 3 ships.", null, "{{new string('x', NoteRules.Longest + 1)}}", " Hates\u0007 hauling. ", {{string.Join(", ", many)}}]}""");

        var read = Notes().Read();

        Assert.Equal(NoteRules.MostNotes, read.Count);
        Assert.Equal("Hates hauling.", read[0]);
        Assert.Equal("Note a.", read[1]);
    }

    [Fact]
    public void AFileNotNotes_IsLeftAsItIs_ReadAsNone_AndNotWrittenOver_UntilErased()
    {
        File.WriteAllText(FilePath, "MARKERNOTJSON {");
        var notes = Notes();

        Assert.Empty(notes.Read());
        Assert.Equal(NoteOutcome.NotWritten, notes.Keep("Hates hauling.", null));
        Assert.Equal("MARKERNOTJSON {", File.ReadAllText(FilePath));
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);

        Assert.True(notes.EraseAll());
        Assert.Equal(NoteOutcome.Kept, notes.Keep("Hates hauling.", null));
    }

    [Fact]
    public void Keep_WhileAnotherProcessHoldsTheLock_GivesUp_AndWritesNothing()
    {
        var notes = Notes();
        using (new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(NoteOutcome.NotWritten, notes.Keep("Hates hauling.", null));
            Assert.False(notes.EraseAll());
        }

        Assert.Empty(notes.Read());
        Assert.Equal(NoteOutcome.Kept, notes.Keep("Hates hauling.", null));
    }

    [Fact]
    public void Keep_AChangeAnotherInstanceMade_IsKept()
    {
        var app = Notes();
        var console = Notes();
        app.Keep("Hates hauling.", null);
        app.Keep("Flies the Cutlass.", null);
        Assert.Equal(2, app.Read().Count);

        console.Erase(0);
        app.Keep("Swears at Yela.", null);

        Assert.Equal(["Flies the Cutlass.", "Swears at Yela."], Notes().Read());
    }
}
