using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Overlay;

/// <summary>
/// A line the conversation panel shows: its <paramref name="Time"/> of day, its text cleaned (GAME-22), and whether it is
/// what the player said or typed, which reads apart from what answered it.
/// </summary>
internal sealed record ConversationPanelLine(int Id, string Time, string Text, bool Player);

/// <summary>
/// What the conversation panel shows, which its view binds to with compiled bindings (docs/overlay.md "The Conversation
/// Panel and Typed Questions"): the history to scroll back through, as the background app holds it, asked for as the
/// panel opens and followed line by line after; a field for a typed question, at most
/// <see cref="UiMessage.LongestTypedQuestion"/> characters, sent and cleared on Enter; and the line that says each
/// question stands alone. The text came from the player, the LLM or the game, so each line is cleaned before it is shown
/// (GAME-22). It is held in memory only (DATA-19). Used on the UI thread only.
/// </summary>
internal sealed class ConversationPanelModel : INotifyPropertyChanged
{
    /// <summary>
    /// The line under the field: the LLM keeps nothing between exchanges (DATA-19), though the panel looks like a chat,
    /// so that the player doesn't type "and last month?" and get a wrong answer.
    /// </summary>
    public const string StandsAlone = "Each question stands alone. Mags doesn't remember earlier ones.";

    /// <summary>The most lines the panel holds, as the history does, so that it can't grow past it.</summary>
    public const int MostLines = 200;

    private string _field = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with a question to send, trimmed, as the player presses Enter.</summary>
    public event Action<string>? AskRequested;

    /// <summary>The lines, oldest first.</summary>
    public ObservableCollection<ConversationPanelLine> Lines { get; } = [];

    /// <summary>The field's text, the question being typed.</summary>
    public string Field
    {
        get => _field;
        set
        {
            var held = Cut(value ?? "");
            if (_field == held)
            {
                return;
            }

            _field = held;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Field)));
        }
    }

    /// <summary>
    /// Sends the field's question, trimmed, and clears the field; an empty one sends nothing. Whether one was sent.
    /// </summary>
    public bool Send()
    {
        var question = _field.Trim();
        if (question.Length == 0)
        {
            return false;
        }

        Field = "";
        AskRequested?.Invoke(question);
        return true;
    }

    /// <summary>
    /// A question that could not be sent, as when the link went as Enter was pressed, put back in the field unless the
    /// player has typed another since, so that it is not lost unseen.
    /// </summary>
    public void GiveBack(string question)
    {
        if (_field.Length == 0)
        {
            Field = question;
        }
    }

    /// <summary>
    /// <paramref name="text"/> cut to <see cref="UiMessage.LongestTypedQuestion"/> characters, short of a pair of
    /// surrogates the cut would split, so that the field never holds half of one.
    /// </summary>
    public static string Cut(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= UiMessage.LongestTypedQuestion)
        {
            return text;
        }

        var end = char.IsHighSurrogate(text[UiMessage.LongestTypedQuestion - 1]) ? UiMessage.LongestTypedQuestion - 1 : UiMessage.LongestTypedQuestion;
        return text[..end];
    }

    /// <summary>The whole history the app sent, in place of what the panel held.</summary>
    public void Show(AppMessage.Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        Lines.Clear();
        foreach (var line in conversation.Lines.TakeLast(MostLines))
        {
            Lines.Add(Shown(line));
        }
    }

    /// <summary>
    /// A line the app sent as it was added, below the others, unless the history already holds it, as when it came just
    /// before the history did; the oldest goes past <see cref="MostLines"/>.
    /// </summary>
    public void Add(AppMessage.ConversationLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (Lines.Count > 0 && Lines[^1].Id >= line.Id)
        {
            return;
        }

        Lines.Add(Shown(line));
        while (Lines.Count > MostLines)
        {
            Lines.RemoveAt(0);
        }
    }

    /// <summary>The link went: the panel clears, since what it shows is the app's to say.</summary>
    public void Clear() => Lines.Clear();

    /// <summary>A line as the panel shows it: cleaned, a command sent with a check mark, and what the player said quoted.</summary>
    public static ConversationPanelLine Shown(AppMessage.ConversationLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var text = UnsafeCharacters.Replace(line.Text);
        var player = line.Kind is ConversationKind.Heard or ConversationKind.Typed;
        return new ConversationPanelLine(
            line.Id,
            line.Time.ToString("HH:mm", CultureInfo.InvariantCulture),
            line.Kind switch
            {
                ConversationKind.Sent => $"✓ {text}",
                ConversationKind.Heard or ConversationKind.Typed => $"“{text}”",
                _ => text,
            },
            player);
    }
}
