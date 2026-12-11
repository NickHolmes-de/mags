namespace Mags.Voice.Llm;

/// <summary>
/// The hourly bound on exchanges with cloud services (CLOUD-7): at most 60 start in any 60 minutes. The start times are
/// kept in memory only, and an exchange counts once it starts, whether it ends in an answer or not.
/// </summary>
public sealed class ExchangeBudget(TimeProvider time)
{
    /// <summary>The most exchanges in <see cref="Window"/>.</summary>
    public const int Most = 60;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private readonly Lock _gate = new();
    private readonly Queue<DateTimeOffset> _starts = new();

    /// <summary>
    /// Counts an exchange that starts now; false, counting nothing, when the bound is reached, or when fewer than
    /// <paramref name="leave"/> of the hour's exchanges remain, so that a moment's exchange never costs the player an
    /// answer (docs/voice-callouts.md "The Bounds").
    /// </summary>
    public bool TryStart(int leave = 0)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            while (_starts.Count > 0 && now - _starts.Peek() >= Window)
            {
                _starts.Dequeue();
            }

            if (_starts.Count >= Most || Most - _starts.Count < leave)
            {
                return false;
            }

            _starts.Enqueue(now);
            return true;
        }
    }
}
