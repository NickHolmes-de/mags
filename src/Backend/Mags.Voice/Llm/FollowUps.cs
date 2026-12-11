namespace Mags.Voice.Llm;

/// <summary>What <see cref="FollowUps"/> holds: the player's words, oldest first, and Mags's last answer, or null.</summary>
/// <param name="Unasked">Whether the answer is a remark he made at a moment, unasked (docs/voice-callouts.md "The Exchange").</param>
public sealed record FollowUpsHeld(IReadOnlyList<string> Words, string? Answer, bool Unasked = false)
{
    /// <summary>Nothing held.</summary>
    public static FollowUpsHeld None { get; } = new([], null);
}

/// <summary>
/// The player's words of the last two exchanges that ended in an answer, and Mags's answer in the last of them when its
/// exchange ran no query, held in memory alone and sent before the next question's words, so that a follow-up ("and
/// last month?") is understood and an answer to his question back ("which ship?") is used (docs/voice-llm.md "One
/// Exchange", DATA-31). It never holds a query's result or a tool's input, nor an answer of an exchange that ran a
/// query, since either may hold text from the game and would stop a command under GAME-16. A remark Mags made at a
/// moment is held as his last answer, marked as unasked (<see cref="Remarked"/>, #719). It drops them five minutes
/// after the last exchange ended, on a timer so that they are not held past it, and at <see cref="Forget"/>, which the
/// shutdown calls.
/// </summary>
public sealed class FollowUps(TimeProvider time) : IDisposable
{
    /// <summary>The most exchanges whose words are held.</summary>
    public const int Most = 2;

    /// <summary>
    /// The most characters of an answer held: its end is kept, where a question back or an offer comes, so that a long
    /// story can't swell every request for five minutes.
    /// </summary>
    public const int LongestAnswer = 1000;

    /// <summary>How long after the last exchange ended the words are dropped.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly List<string> _words = [];
    private string? _answer;
    private bool _unasked;
    private ITimer? _timer;
    private long _endedAt;
    private long _endings;
    private bool _forgotten;

    /// <summary>The words held, oldest first; empty when none or once five quiet minutes have passed.</summary>
    public IReadOnlyList<string> Earlier()
    {
        lock (_gate)
        {
            DropIfQuietLocked();
            return [.. _words];
        }
    }

    /// <summary>
    /// Mags's answer in the last exchange that ended in one, when that exchange ran no query; null otherwise, or once
    /// five quiet minutes have passed.
    /// </summary>
    public string? LastAnswer()
    {
        lock (_gate)
        {
            DropIfQuietLocked();
            return _answer;
        }
    }

    /// <summary>
    /// The words held, oldest first, and the last answer, read together, so that the timer can't drop one between the
    /// two reads.
    /// </summary>
    public FollowUpsHeld Held()
    {
        lock (_gate)
        {
            DropIfQuietLocked();
            return new([.. _words], _answer, _answer is not null && _unasked);
        }
    }

    /// <summary>
    /// The player moved on without the LLM, by a command a fixed phrase matched: the last answer is dropped, so that a
    /// question or an offer in it is not read into a later exchange as still open. The words stay.
    /// </summary>
    public void MovedOn()
    {
        lock (_gate)
        {
            _answer = null;
        }
    }

    /// <summary>
    /// An exchange ended: its words are held when it ended in an answer, as the newest of at most two, with
    /// <paramref name="answer"/> in place of the answer before, and the five minutes start again from now, whatever its
    /// ending.
    /// </summary>
    /// <param name="answer">
    /// What Mags said, given only for an exchange that ended in an answer and ran no query; null drops the answer
    /// before, so that an older one is never taken for the last.
    /// </param>
    public void Ended(string words, bool answered, string? answer = null)
    {
        ArgumentNullException.ThrowIfNull(words);
        lock (_gate)
        {
            if (_forgotten)
            {
                return;
            }

            if (answered)
            {
                _words.Add(words);
                if (_words.Count > Most)
                {
                    _words.RemoveAt(0);
                }

                (_answer, _unasked) = (Cut(answer), false);
            }

            if (_words.Count == 0 && _answer is null)
            {
                return;
            }

            RestartLocked();
        }
    }

    /// <summary>
    /// Mags made <paramref name="remark"/> at a moment, unasked: it replaces the answer held, adds no words of the
    /// player's, and the five minutes start again from now, so that the player's reply to it is understood (#719).
    /// </summary>
    public void Remarked(string remark)
    {
        ArgumentNullException.ThrowIfNull(remark);
        lock (_gate)
        {
            if (_forgotten)
            {
                return;
            }

            (_answer, _unasked) = (Cut(remark), true);
            RestartLocked();
        }
    }

    /// <summary>Drops the words and the answer for good, at the shutdown: none is held after it.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            _forgotten = true;
            DropLocked();
        }
    }

    public void Dispose() => Forget();

    /// <summary>
    /// The timer of <paramref name="ending"/> fired: the words are dropped unless a later exchange has ended since, whose
    /// own timer then holds them, so that a callback already under way as its timer was replaced drops nothing.
    /// </summary>
    private void Drop(long ending)
    {
        lock (_gate)
        {
            if (ending == _endings)
            {
                DropLocked();
            }
        }
    }

    /// <summary>
    /// The last <see cref="LongestAnswer"/> characters of the answer, never starting inside a surrogate pair; the
    /// answer as it is when shorter, and null with none.
    /// </summary>
    private static string? Cut(string? answer)
    {
        if (answer is not { Length: > LongestAnswer })
        {
            return answer;
        }

        var start = answer.Length - LongestAnswer;
        return answer[(char.IsLowSurrogate(answer[start]) ? start + 1 : start)..];
    }

    /// <summary>Starts the five minutes again from now.</summary>
    private void RestartLocked()
    {
        _endedAt = time.GetTimestamp();
        _timer?.Dispose();
        var ending = ++_endings;
        _timer = time.CreateTimer(_ => Drop(ending), null, Quiet, Timeout.InfiniteTimeSpan);
    }

    // The timer drops them; this holds the bound should it fire late.
    private void DropIfQuietLocked()
    {
        if ((_words.Count > 0 || _answer is not null) && time.GetElapsedTime(_endedAt) >= Quiet)
        {
            DropLocked();
        }
    }

    private void DropLocked()
    {
        _words.Clear();
        _answer = null;
        _timer?.Dispose();
        _timer = null;
    }
}
