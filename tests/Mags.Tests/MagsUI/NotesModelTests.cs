using Mags.Protocol;
using Mags.Tests.Voice;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class NotesModelTests
{
    private readonly NotesModel _model = new();
    private readonly List<UiMessage> _erases = [];

    public NotesModelTests()
    {
        _model.EraseRequested += _erases.Add;
    }

    private static AppMessage.MagsNotes Notes(NoteErasure? erasure, params string[] kept) => new(kept, erasure);

    [Fact]
    public void Show_TheNotes_ListsEachAfterItsLetter_Cleaned()
    {
        _model.Show(Notes(null, "Hates hauling.", "Flies the\u001b Cutlass."));

        Assert.Equal(["a", "b"], _model.Rows.Select(r => r.Letter));
        Assert.Equal("Hates hauling.", _model.Rows[0].Text);
        Assert.DoesNotContain('\u001b', _model.Rows[1].Text);
        Assert.Equal("Mags keeps 2 notes on you, of at most 10.", _model.SummaryText);
        Assert.True(_model.CanAct);
        Assert.Equal("", _model.OutcomeText);
    }

    [Fact]
    public void Show_NoNotes_SaysSo()
    {
        _model.Show(Notes(null));

        Assert.Equal("Mags keeps no notes on you.", _model.SummaryText);
        Assert.Empty(_model.Rows);
    }

    [Fact]
    public void Show_MoreThanTen_ShowsTheFirstTen()
    {
        _model.Show(Notes(null, [.. Enumerable.Range(0, 12).Select(i => $"Note {i}.")]));

        Assert.Equal(NoteBounds.MostNotes, _model.Rows.Count);
        Assert.Equal("j", _model.Rows[^1].Letter);
    }

    [Fact]
    public void Show_NoListOrANullNote_ShowsTheRest_WithoutThrowing()
    {
        _model.Show(new AppMessage.MagsNotes(null!, null));
        Assert.Empty(_model.Rows);

        _model.Show(new AppMessage.MagsNotes(["Hates hauling.", null!, "Flies the Cutlass."], null));
        Assert.Equal(["a", "c"], _model.Rows.Select(r => r.Letter));
    }

    [Fact]
    public void Show_Null_ShowsNothing_AndNothingCanBeErased()
    {
        _model.Show(Notes(null, "Hates hauling."));

        _model.Show(null);

        Assert.Equal("", _model.SummaryText);
        Assert.Empty(_model.Rows);
        Assert.False(_model.CanAct);
    }

    [Fact]
    public void Erase_SendsThePlaceAndTheNoteAsSent_AndWaitsForTheAnswer()
    {
        _model.Show(Notes(null, "Hates hauling.", "Flies the\u001b Cutlass."));

        _model.Rows[1].Erase.Execute(null);
        _model.Rows[0].Erase.Execute(null);

        // The note goes back as the app sent it, not as cleaned, so that the app finds it.
        Assert.Equal([new UiMessage.EraseNote(1, "Flies the\u001b Cutlass.")], _erases);
        Assert.False(_model.CanAct);
    }

    [Fact]
    public void Show_TheAnswerToAnErase_SaysWhatBecameOfIt_AndTakesErasesAgain()
    {
        _model.Show(Notes(null, "Hates hauling.", "Flies the Cutlass."));
        _model.Rows[0].Erase.Execute(null);

        _model.Show(Notes(NoteErasure.Erased, "Flies the Cutlass."));

        Assert.Equal("The note was erased. The notes after it move up a letter.", _model.OutcomeText);
        Assert.True(_model.CanAct);

        _model.Rows[0].Erase.Execute(null);
        _model.Show(Notes(NoteErasure.Changed, "Swears at Yela."));
        Assert.StartsWith("Nothing was erased, since the notes had changed", _model.OutcomeText, StringComparison.Ordinal);

        _model.Rows[0].Erase.Execute(null);
        _model.Show(Notes(NoteErasure.NotWritten, "Swears at Yela."));
        Assert.Equal("The notes can't be erased now; try again.", _model.OutcomeText);
    }

    [Fact]
    public void EraseAll_AsksToConfirm_ThenSends()
    {
        _model.Show(Notes(null, "Hates hauling."));

        _model.EraseAll.Execute(null);
        Assert.True(_model.ConfirmingAll);
        Assert.Empty(_erases);

        _model.ConfirmEraseAll.Execute(null);
        Assert.Equal([new UiMessage.EraseAllNotes()], _erases);
        Assert.False(_model.ConfirmingAll);

        _model.Show(Notes(NoteErasure.Erased));
        Assert.Equal("Every note was erased.", _model.OutcomeText);
    }

    [Fact]
    public void CancelEraseAll_SendsNothing()
    {
        _model.Show(Notes(null, "Hates hauling."));

        _model.EraseAll.Execute(null);
        _model.CancelEraseAll.Execute(null);
        _model.ConfirmEraseAll.Execute(null);

        Assert.False(_model.ConfirmingAll);
        Assert.Empty(_erases);
    }

    [Fact]
    public void EraseAll_WithNoNotes_AsksNothing()
    {
        _model.Show(Notes(null));

        _model.EraseAll.Execute(null);

        Assert.False(_model.ConfirmingAll);
    }

    [Fact]
    public void NotSent_SaysSo_AndTakesErasesAgain()
    {
        _model.Show(Notes(null, "Hates hauling."));
        _model.Rows[0].Erase.Execute(null);

        _model.NotSent();

        Assert.True(_model.CanAct);
        Assert.Equal("Nothing was erased, since the app can't be reached.", _model.OutcomeText);
    }

    [Fact]
    public void Show_TheNotesPage_AsksForTheNotes()
    {
        var settings = new SettingsModel(new StatusModel(), new FakeKeyStore());
        var asked = 0;
        settings.Notes.ListWanted += () => asked++;

        settings.Show(SettingsPage.Notes);

        Assert.Equal(1, asked);
        Assert.Equal("Mags's Notes", settings.Notes.Title);
    }
}
