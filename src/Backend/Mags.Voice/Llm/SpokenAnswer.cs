using System.Text;
using Mags.Text;
using Mags.Voice.Speaking;

namespace Mags.Voice.Llm;

/// <summary>
/// An exchange's answer as it streams in, split into sentences, each queued to be spoken unchecked (docs/voice-llm-checking.md "Checking the Answer"). In a
/// round that may yet call a tool, the sentences wait for the response's end, so that no preamble is spoken; in the
/// last round, which can call none, each is spoken as it is complete. A speaker's label and the reasoning the answer
/// holds are not spoken (<see cref="SpeakerLabel"/>, <see cref="Reasoning"/>).
/// </summary>
/// <param name="say">Queues what the player hears.</param>
/// <param name="exchange">
/// The exchange's token, which each sentence carries, so that the speaker drops what is still queued once the player
/// has moved on (docs/voice-llm.md "One Exchange").
/// </param>
internal sealed class SpokenAnswer(Action<Saying> say, bool speakAsItComes, CancellationToken exchange)
{
    private readonly StringBuilder _text = new();
    private readonly List<string> _held = [];

    // The next sentence spoken is the answer's first, which may open with a speaker's label.
    private bool _opening = true;

    // Where the next scan for a sentence's end starts: every character before it was judged and ends none. It may be a
    // "No." whose stop waits on the next piece (Sentence.WaitsAt).
    private int _scanned;

    /// <summary>The sentences spoken.</summary>
    public int Sentences { get; private set; }

    /// <summary>The sentences of reasoning held back, at the answer's opening and later.</summary>
    public int HeldBack { get; private set; }

    /// <summary>Takes a piece of the text as it streams in.</summary>
    public void Take(string piece)
    {
        _text.Append(piece);
        while (NextSentence() is { } sentence)
        {
            if (speakAsItComes)
            {
                Speak(sentence);
            }
            else
            {
                _held.Add(sentence);
            }
        }
    }

    /// <summary>The response's end: speaks the sentences held and the rest of the text.</summary>
    public void Finish()
    {
        foreach (var sentence in _held)
        {
            Speak(sentence);
        }

        while (NextSentence(final: true) is { } sentence)
        {
            Speak(sentence);
        }

        var rest = _text.ToString().Trim();
        _text.Clear();
        _scanned = 0;
        if (rest.Length > 0)
        {
            Speak(rest);
        }
    }

    private void Speak(string sentence)
    {
        // The answer never names its speaker: a label it opens with is taken off, and a sentence that was only the
        // label is not spoken (SpeakerLabel). Nor does it speak the model's reasoning: each sentence of it is held back
        // (Reasoning). The sentence after either is read as the opening again, since the model
        // often labels what it says after its reasoning. A later sentence is held back by the narrower rule, which leaves
        // "the player" spoken, as measure-llm reads it (Reasoning.At).
        if (_opening)
        {
            sentence = SpeakerLabel.Off(sentence).Trim();
            if (sentence.Length == 0)
            {
                return;
            }

            if (Reasoning.Is(sentence))
            {
                HeldBack++;
                return;
            }

            _opening = false;
        }
        else if (Reasoning.IsLater(sentence))
        {
            HeldBack++;
            return;
        }

        Sentences++;
        say(new TextSaying(sentence, Exchange: exchange));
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
