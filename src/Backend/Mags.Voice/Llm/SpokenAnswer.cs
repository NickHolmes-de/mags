using System.Text;
using Mags.Text;
using Mags.Voice.Speaking;

namespace Mags.Voice.Llm;

/// <summary>
/// An exchange's answer as it streams in, split into sentences, each queued to be spoken unchecked (docs/voice-llm-checking.md "Checking the Answer"). In a
/// round that may yet call a tool, the sentences wait for the response's end, so that no preamble is spoken; in the
/// last round, which can call none, each is spoken as it is complete. Only what the markers hold is spoken
/// (<see cref="SayMarks"/>): text outside them is held back, and each marker's close ends a sentence. An answer with no
/// marker is spoken whole once the response ends, as it was written. Either way a speaker's label and the reasoning the
/// answer holds are not spoken (<see cref="SpeakerLabel"/>, <see cref="Reasoning"/>, docs/voice-llm.md "The Crew Member").
/// </summary>
/// <param name="say">Queues what the player hears.</param>
/// <param name="exchange">
/// The exchange's token, which each sentence carries, so that the speaker drops what is still queued once the player
/// has moved on (docs/voice-llm.md "One Exchange").
/// </param>
internal sealed class SpokenAnswer(Action<Saying> say, bool speakAsItComes, CancellationToken exchange)
{
    private readonly SayMarks _marks = new();
    private readonly StringBuilder _text = new();
    private readonly List<string> _held = [];
    private readonly ReasoningReader _reader = new();

    // Where the next scan for a sentence's end starts: every character before it was judged and ends none. It may be a
    // "No." whose stop waits on the next piece (Sentence.WaitsAt).
    private int _scanned;

    /// <summary>The sentences spoken.</summary>
    public int Sentences { get; private set; }

    /// <summary>The sentences of reasoning held back, at the answer's opening and later.</summary>
    public int HeldBack { get; private set; }

    /// <summary>Whether a marker opened in the text.</summary>
    public bool Marked => _marks.Opened;

    /// <summary>Whether text was written outside the markers, which was held back.</summary>
    public bool HeldOutside => _marks.Opened && _marks.Outside.Any(char.IsLetterOrDigit);

    /// <summary>Takes a piece of the text as it streams in.</summary>
    public void Take(string piece)
    {
        foreach (var marked in _marks.Take(piece))
        {
            Pass(marked);
        }
    }

    /// <summary>The response's end: speaks the sentences held and the rest of the text.</summary>
    public void Finish()
    {
        foreach (var marked in _marks.Finish())
        {
            Pass(marked);
        }

        foreach (var sentence in _held)
        {
            Speak(sentence);
        }

        if (!_marks.Opened)
        {
            // No marker: the answer is spoken as it was written, through the word rules alone, with any stray tag out.
            _text.Clear().Append(_marks.Outside);
            _scanned = 0;
            Close(Speak);
        }
    }

    /// <summary>Takes what a marker holds, queuing each sentence complete, and the rest at its close.</summary>
    private void Pass(MarkedPiece marked)
    {
        Action<string> queue = speakAsItComes ? Speak : _held.Add;
        _text.Append(marked.Text);
        while (NextSentence() is { } sentence)
        {
            queue(sentence);
        }

        if (marked.Closes)
        {
            Close(queue);
        }
    }

    /// <summary>Gives every sentence left in the text, and the rest as the last, and empties it.</summary>
    private void Close(Action<string> queue)
    {
        while (NextSentence(final: true) is { } sentence)
        {
            queue(sentence);
        }

        var rest = _text.ToString().Trim();
        _text.Clear();
        _scanned = 0;
        if (rest.Length > 0)
        {
            queue(rest);
        }
    }

    private void Speak(string sentence)
    {
        // The answer never names its speaker nor speaks the model's reasoning, read as measure-llm reads it
        // (ReasoningReader, Reasoning.At).
        var read = _reader.Read(sentence);
        if (read.Held)
        {
            HeldBack++;
        }

        if (!read.Spoken)
        {
            return;
        }

        Sentences++;
        say(new TextSaying(read.Text, Exchange: exchange));
    }

    /// <summary>
    /// The first complete sentence, taken from the text: up to where <see cref="Sentence.EndsAt"/> says it ends. The
    /// scan goes on from where the last one stopped, so that a long sentence is not read again for each piece. Until
    /// the response's end (<paramref name="final"/>), a stop that waits on the character after its space
    /// (<see cref="Sentence.WaitsAt"/>) is judged with the next piece, so that "No. 3" is not ended at its stop before
    /// the digit has come.
    /// </summary>
    private string? NextSentence(bool final = false)
    {
        Span<char> window = stackalloc char[6];
        for (var i = _scanned; i + 1 < _text.Length; i++)
        {
            if (_text[i] is not ('.' or '!' or '?'))
            {
                continue;
            }

            // EndsAt reads three characters before the stop and two after it, so a window of those is copied.
            var from = Math.Max(i - 3, 0);
            var count = Math.Min(i + 3, _text.Length) - from;
            _text.CopyTo(from, window, count);
            if (!final && Sentence.WaitsAt(window[..count], i - from))
            {
                _scanned = i;
                return null;
            }

            if (Sentence.EndsAt(window[..count], i - from))
            {
                var sentence = _text.ToString(0, i + 1).Trim();
                _text.Remove(0, i + 2);
                _scanned = 0;
                return sentence;
            }
        }

        // The last character is checked again with the next piece's first.
        _scanned = Math.Max(_text.Length - 1, 0);
        return null;
    }
}
