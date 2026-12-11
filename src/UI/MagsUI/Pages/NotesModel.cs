using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Pages;

/// <summary>
/// Mags's Notes (docs/app-ui.md "The Settings Window", docs/crew-member-store.md "Mags's Notes"): the notes Mags keeps on
/// the player, each after its letter as the briefing names it, each with "Erase", and "Erase all", which asks again
/// before it is sent. The page asks for the notes each time it is opened, and holds none beyond showing them. Once an
/// erase is sent, the page's buttons are off until the app's answer, which says what became of it, so that no second
/// erase names a list since changed.
/// </summary>
internal sealed class NotesModel : PageModel, INotifyPropertyChanged
{
    private AppMessage.MagsNotes? _notes;
    private bool _waiting;
    private bool _confirmingAll;
    private bool _askedAll;
    private string _outcome = "";

    public NotesModel()
        : base(SettingsPage.Notes)
    {
        EraseAll = new RelayCommand(() =>
        {
            if (CanAct && Rows.Count > 0)
            {
                ConfirmingAll = true;
            }
        });
        ConfirmEraseAll = new RelayCommand(() =>
        {
            if (CanAct && ConfirmingAll)
            {
                Send(new UiMessage.EraseAllNotes(), all: true);
            }
        });
        CancelEraseAll = new RelayCommand(() => ConfirmingAll = false);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the page wants the notes from the app.</summary>
    public event Action? ListWanted;

    /// <summary>Raised with an erase the player asked for: an <c>eraseNote</c> or an <c>eraseAllNotes</c>.</summary>
    public event Action<UiMessage>? EraseRequested;

    /// <summary>How many notes Mags keeps, or that he keeps none; empty before the app has sent them.</summary>
    public string SummaryText => _notes switch
    {
        null => "",
        _ when Rows.Count == 0 => "Mags keeps no notes on you.",
        _ when Rows.Count == 1 => $"Mags keeps 1 note on you, of at most {NoteBounds.MostNotes}.",
        _ => $"Mags keeps {Rows.Count} notes on you, of at most {NoteBounds.MostNotes}.",
    };

    /// <summary>The notes, each after its letter, cleaned (GAME-22); at most <see cref="NoteBounds.MostNotes"/>.</summary>
    public IReadOnlyList<NoteRow> Rows { get; private set; } = [];

    /// <summary>Whether the page's buttons can be pressed: the notes have come, and no erase waits for its answer.</summary>
    public bool CanAct => _notes is not null && !_waiting;

    /// <summary>Whether "Erase all" asks to be confirmed.</summary>
    public bool ConfirmingAll
    {
        get => _confirmingAll;
        private set
        {
            if (_confirmingAll == value)
            {
                return;
            }

            _confirmingAll = value;
            Raise(nameof(ConfirmingAll));
        }
    }

    /// <summary>What became of the last erase; empty when none was asked for since the notes were last listed.</summary>
    public string OutcomeText => _outcome;

    /// <summary>Asks to confirm erasing every note.</summary>
    public ICommand EraseAll { get; }

    /// <summary>Erases every note, once confirmed.</summary>
    public ICommand ConfirmEraseAll { get; }

    /// <summary>Keeps the notes after all.</summary>
    public ICommand CancelEraseAll { get; }

    /// <summary>The page was opened: it asks the app for the notes.</summary>
    public void Opened()
    {
        _outcome = "";
        Raise(nameof(OutcomeText));
        ListWanted?.Invoke();
    }

    /// <summary>Shows the notes the app sent, with what became of an erase; null while the window waits for them, as after it connected again.</summary>
    public void Show(AppMessage.MagsNotes? notes)
    {
        _notes = notes;
        _waiting = false;
        ConfirmingAll = false;
        Rows = notes is null
            ? []
            : [.. (notes.Kept ?? []).Take(NoteBounds.MostNotes)
                .Select((note, index) => (Note: note, Index: index))

                // A note that is no text, in a message the UI trusts no more than any, is not shown; the others keep their letters.
                .Where(row => row.Note is not null)
                .Select(row => new NoteRow(NoteLetter(row.Index), UnsafeCharacters.Replace(row.Note), new RelayCommand(() => Erase(row.Index, row.Note))))];
        _outcome = notes?.Erasure switch
        {
            null => notes is null ? "" : _outcome,
            NoteErasure.Erased => _askedAll ? "Every note was erased." : "The note was erased. The notes after it move up a letter.",
            NoteErasure.Changed => "Nothing was erased, since the notes had changed. They are shown as they are now.",
            _ => "The notes can't be erased now; try again.",
        };
        Raise(nameof(Rows));
        Raise(nameof(SummaryText));
        Raise(nameof(CanAct));
        Raise(nameof(OutcomeText));
    }

    /// <summary>On the UI thread: an erase could not be sent, since no app was connected; the page says so.</summary>
    public void NotSent()
    {
        _waiting = false;
        _outcome = "Nothing was erased, since the app can't be reached.";
        Raise(nameof(CanAct));
        Raise(nameof(OutcomeText));
    }

    /// <summary>The letter the briefing names the note at <paramref name="index"/> by, from a.</summary>
    private static string NoteLetter(int index) => new((char)('a' + index), 1);

    private void Erase(int index, string note)
    {
        if (CanAct)
        {
            Send(new UiMessage.EraseNote(index, note), all: false);
        }
    }

    private void Send(UiMessage erase, bool all)
    {
        _waiting = true;
        _askedAll = all;
        ConfirmingAll = false;
        _outcome = "";
        Raise(nameof(CanAct));
        Raise(nameof(OutcomeText));
        EraseRequested?.Invoke(erase);
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One of Mags's notes: its letter, its text cleaned, and the command that erases it.</summary>
internal sealed record NoteRow(string Letter, string Text, ICommand Erase);
