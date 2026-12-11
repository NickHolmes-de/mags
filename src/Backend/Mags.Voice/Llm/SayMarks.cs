using System.Text;

namespace Mags.Voice.Llm;

/// <summary>
/// The markers of what Mags says (docs/voice-llm.md "The Crew Member", #729): the persona asks the model to write what
/// he says inside <see cref="Open"/> and <see cref="Close"/>, and only what a marker holds is spoken, so that reasoning
/// in any form is never heard. It reads the text as it streams in, a tag split across two pieces included: what a marker
/// holds is given as it comes, with each marker's close; the text outside every marker is kept apart, never spoken. A
/// stray close outside a marker, or a stray open inside one, is dropped. Tags are read in any case.
/// </summary>
public sealed class SayMarks
{
    /// <summary>The tag that opens what Mags says.</summary>
    public const string Open = "<say>";

    /// <summary>The tag that closes what Mags says.</summary>
    public const string Close = "</say>";

    private readonly StringBuilder _pending = new();
    private readonly StringBuilder _outside = new();

    /// <summary>Whether a marker has opened.</summary>
    public bool Opened { get; private set; }

    /// <summary>Whether the text read is inside a marker now.</summary>
    public bool Inside { get; private set; }

    // Whether a tag was taken out just before what is read outside next, so that the stretches either side of it are
    // kept apart by one space.
    private bool _tagBefore;

    /// <summary>
    /// The text written outside every marker, with every tag taken out, stray ones and one cut at the end included, and
    /// the stretches either side of a tag kept apart by one space, trimmed; empty when none. With no marker, it is the
    /// text as written, but for those tags, so that one the model wrote without its pair is never spoken.
    /// </summary>
    public string Outside => _outside.ToString().Trim();

    /// <summary>Reads <paramref name="text"/> whole, as a response that has ended.</summary>
    public static MarkedText Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var marks = new SayMarks();
        var said = new List<string>();
        var current = new StringBuilder();
        foreach (var piece in marks.Take(text).Concat(marks.Finish()))
        {
            current.Append(piece.Text);
            if (piece.Closes)
            {
                if (current.ToString().Trim() is { Length: > 0 } inside)
                {
                    said.Add(inside);
                }

                current.Clear();
            }
        }

        return marks.Opened
            ? new(Marked: true, said, marks.Outside)
            : new(Marked: false, marks.Outside is { Length: > 0 } whole ? [whole] : [], string.Empty);
    }

    /// <summary>
    /// <paramref name="text"/> with a stop added where it ends with none, so that a marker's close, which ended its
    /// sentence, still ends it once the texts are joined into one saying.
    /// </summary>
    public static string Ended(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 || text[^1] is '.' or '!' or '?' or '…' or '"' or '\'' or '’' or '”' or ')' ? text : text + ".";
    }

    /// <summary>Takes the next piece of the text, and gives what of it a marker holds, in order, with each close.</summary>
    public IReadOnlyList<MarkedPiece> Take(string piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        _pending.Append(piece);
        var pieces = new List<MarkedPiece>();
        while (true)
        {
            var text = _pending.ToString();
            var open = text.IndexOf(Open, StringComparison.OrdinalIgnoreCase);
            var close = text.IndexOf(Close, StringComparison.OrdinalIgnoreCase);
            var (at, length, opens) = (open, close) switch
            {
                ( < 0, < 0) => (-1, 0, false),
                ( >= 0, < 0) => (open, Open.Length, true),
                ( < 0, >= 0) => (close, Close.Length, false),
                _ => open < close ? (open, Open.Length, true) : (close, Close.Length, false),
            };

            if (at < 0)
            {
                // What may be the start of a tag waits for the next piece; the rest is read now.
                var keep = TagStartAtEnd(text);
                Pass(text[..^keep], pieces);
                _pending.Remove(0, text.Length - keep);
                return pieces;
            }

            Pass(text[..at], pieces);
            _pending.Remove(0, at + length);
            _tagBefore = true;
            if (opens && !Inside)
            {
                Opened = true;
                Inside = true;
            }
            else if (!opens && Inside)
            {
                Inside = false;
                pieces.Add(new(string.Empty, Closes: true));
            }
        }
    }

    /// <summary>
    /// The response's end: a marker left open is closed, since the output cap may cut it, and what may have been the start
    /// of a tag is dropped.
    /// </summary>
    public IReadOnlyList<MarkedPiece> Finish()
    {
        var pieces = new List<MarkedPiece>();
        var rest = _pending.ToString();
        _pending.Clear();
        Pass(rest[..^TagStartAtEnd(rest)], pieces);
        if (Inside)
        {
            Inside = false;
            pieces.Add(new(string.Empty, Closes: true));
        }

        return pieces;
    }

    private void Pass(string text, List<MarkedPiece> pieces)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (Inside)
        {
            pieces.Add(new(text, Closes: false));
            return;
        }

        // Kept as written, but where a tag stood between two stretches: one space keeps them apart.
        if (_tagBefore && _outside.Length > 0)
        {
            text = text.TrimStart();
            if (text.Length == 0)
            {
                return;
            }

            if (!char.IsWhiteSpace(_outside[^1]))
            {
                _outside.Append(' ');
            }
        }

        _tagBefore = false;
        _outside.Append(text);
    }

    /// <summary>How many characters at the end of <paramref name="text"/> may start a tag that the next piece ends.</summary>
    private static int TagStartAtEnd(string text)
    {
        for (var length = Math.Min(Close.Length - 1, text.Length); length > 0; length--)
        {
            var end = text.AsSpan(text.Length - length);
            if (Open.AsSpan().StartsWith(end, StringComparison.OrdinalIgnoreCase) || Close.AsSpan().StartsWith(end, StringComparison.OrdinalIgnoreCase))
            {
                return length;
            }
        }

        return 0;
    }
}

/// <summary>A piece of what a marker holds, as it streams in.</summary>
/// <param name="Text">The text; empty for a close alone.</param>
/// <param name="Closes">Whether the marker closes after it.</param>
public readonly record struct MarkedPiece(string Text, bool Closes);

/// <summary>A response's text read whole for its markers (<see cref="SayMarks.Read"/>).</summary>
/// <param name="Marked">Whether any marker opened; when not, the text is read as it was written, through the word rules.</param>
/// <param name="Said">
/// What each marker held, trimmed, in order, an empty one left out; when none opened, the whole text, trimmed, as one.
/// </param>
/// <param name="Outside">The text outside every marker, never spoken; empty when none, and when none opened.</param>
public sealed record MarkedText(bool Marked, IReadOnlyList<string> Said, string Outside)
{
    /// <summary>Whether text was held back outside the markers.</summary>
    public bool HeldOutside => Outside.Any(char.IsLetterOrDigit);
}
