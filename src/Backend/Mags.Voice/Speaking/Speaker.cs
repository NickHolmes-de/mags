using System.Globalization;
using Mags.Logging;
using Mags.Protocol.Text;

namespace Mags.Voice.Speaking;

/// <summary>
/// The one queue everything the app says goes through, on a thread of its own from voice's load to the app's exit
/// (docs/voice-callouts.md "The Rules", docs/voice-speaking.md "The Speaking Voice"). One thing plays at a time: an answer first, then a callout, then a
/// debrief, then a remark, each of the last two letting an answer or a callout in between its sentences. Nothing starts while a push-to-talk button is held, and a
/// press stops what plays at once and drops it. A callout that waited 30 seconds, or whose condition is gone, is
/// dropped. Dynamic text is shown sentence by sentence as written, each handed to the voice and, when it says nothing,
/// held for its reading time; <see cref="SilentVoice"/> says nothing, so every sentence is. A clip that is missing has
/// a Windows system sound stand in for it. In the silent mode nothing plays: each saying raises its lines and is held
/// for their reading time (docs/voice.md "The Silent Mode"). The log names clips and counts, never a word of the text
/// (DATA-19).
/// </summary>
/// <param name="voice">The voice that says dynamic text: <see cref="SilentVoice"/> while the app has none.</param>
/// <param name="standIn">Plays the system sound that stands in for a missing clip, given the clip's name.</param>
public sealed class Speaker(IAudioOutput output, ISpeechSynthesis voice, ClipFiles clips, Action<string> standIn, TimeProvider time, AppLog log) : IDisposable
{
    /// <summary>The longest a callout waits to play.</summary>
    public static readonly TimeSpan CalloutWait = TimeSpan.FromSeconds(30);

    /// <summary>The longest a remark waits to play, as a callout does, since it speaks of a moment that passes.</summary>
    public static readonly TimeSpan RemarkWait = TimeSpan.FromSeconds(30);

    /// <summary>A line's reading time when nothing says it, before its words' (docs/voice.md "The Silent Mode").</summary>
    public static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(1.5);

    /// <summary>What each word adds to a line's reading time.</summary>
    public static readonly TimeSpan ReadingTimePerWord = TimeSpan.FromSeconds(0.3);

    private readonly Lock _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEventSlim _quiet = new(true);
    private readonly List<(Saying Saying, long QueuedAt)> _queue = [];
    private readonly Dictionary<string, float[]?> _clips = new(StringComparer.Ordinal);

    private Thread? _thread;
    private bool _running;
    private bool _disposed;
    private bool _held;
    private CancellationTokenSource? _current;

    // What plays: within a debrief, what plays between two of its sentences.
    private Saying? _playing;

    // Everything playing, a debrief or a remark with what plays between two of its sentences, for Busy.
    private readonly List<Saying> _sounding = [];

    private bool _clipsMissing;
    private bool _silent;

    // Set by CheckAgain, so that the speaker's thread, which alone reads the clips' cache, forgets the clips it holds
    // before it next plays one, so that a clip placed meanwhile is read anew.
    private bool _forgetClips;

    // Read and written on the speaker's thread only: whether a line started since the speaker last went quiet.
    private bool _spoke;

    /// <summary>Raised on any thread when <see cref="ClipsMissing"/> changes.</summary>
    public event Action? NotesChanged;

    /// <summary>
    /// Raised on the speaker's thread as a line starts: a clip's words as its samples begin or a system sound stands in
    /// for it, and each sentence of dynamic text as it is shown, so that the overlay keeps in step with the queue
    /// (docs/overlay.md "The Voice Panel"). A saying dropped raises nothing.
    /// </summary>
    public event Action<SpokenLine>? Started;

    /// <summary>
    /// Raised on the speaker's thread once nothing is left to say after a line <see cref="Started"/>: no saying is
    /// queued, or a button is held, so that the overlay's voice panel knows the speech has ended.
    /// </summary>
    public event Action? Finished;

    /// <summary>Whether a clip was missing or stale at the start, so that a system sound stands in for it.</summary>
    public bool ClipsMissing
    {
        get
        {
            lock (_gate)
            {
                return _clipsMissing;
            }
        }
    }

    /// <summary>
    /// Whether a voice that speaks stands behind the seam, so that a remark, which is never only shown, may be asked for
    /// (docs/voice-callouts.md "When He Never Speaks"); false while <see cref="SilentVoice"/> does.
    /// </summary>
    public bool HasVoice => voice is not SilentVoice;

    /// <summary>Whether the silent mode is on (<see cref="SetSilent"/>).</summary>
    public bool Silent
    {
        get
        {
            lock (_gate)
            {
                return _silent;
            }
        }
    }

    /// <summary>
    /// Starts the queue's thread, as voice loads with the app, and checks the clips. The queue then runs until the app
    /// exits (<see cref="Dispose"/>); a second start, or one after it, does nothing.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_running || _disposed)
            {
                return;
            }

            _running = true;
            _held = false;
        }

        var stale = clips.Stale();
        if (stale.Count > 0)
        {
            log.Info($"Clips missing, so a system sound stands in for them: {string.Join(", ", stale.Select(c => c.Name))}");
        }

        SetClipsMissing(stale.Count > 0);
        _thread = new Thread(Run) { IsBackground = true, Name = "Speaker" };
        _thread.Start();
    }

    /// <summary>
    /// Switches the silent mode (docs/voice.md "The Silent Mode"): nothing plays from the next saying, and each is shown
    /// for its reading time instead. Nothing after the exit.
    /// </summary>
    public void SetSilent(bool silent)
    {
        lock (_gate)
        {
            if (_disposed || _silent == silent)
            {
                return;
            }

            _silent = silent;
        }

        log.Info(silent ? "The silent mode is on" : "The silent mode is off");
    }

    /// <summary>
    /// Checks the clips again, as "Try voice again" asks, so that clips placed while the app runs are taken up with no
    /// restart (docs/voice.md "Loading Voice"): it reads <c>clips.txt</c> again and forgets the clips it holds, so that
    /// one placed meanwhile plays. Nothing before the start or after the exit.
    /// </summary>
    public void CheckAgain()
    {
        lock (_gate)
        {
            if (!_running || _disposed)
            {
                return;
            }

            _forgetClips = true;
        }

        var stale = clips.Stale();
        log.Info(stale.Count > 0 ? $"Checked the clips again: still missing {string.Join(", ", stale.Select(c => c.Name))}" : "Checked the clips again: none is missing");
        SetClipsMissing(stale.Count > 0);
    }

    /// <summary>
    /// Stops what plays and drops what waits, and nothing starts again, without waiting for anything, so that the
    /// shutdown's first step silences the app at once and leaves the waits to <see cref="Dispose"/> (docs/app.md
    /// "Shutting Down").
    /// </summary>
    public void Silence()
    {
        List<(Saying Saying, long QueuedAt)> dropped;
        lock (_gate)
        {
            dropped = [.. _queue];
            _queue.Clear();
            _held = true;
            _current?.Cancel();
        }

        Dropped(dropped);
    }

    /// <summary>Tells each clip dropped from the queue that it will not play.</summary>
    private static void Dropped(List<(Saying Saying, long QueuedAt)> dropped)
    {
        foreach (var (saying, _) in dropped)
        {
            if (saying.Value is ClipSaying { Ended: { } ended })
            {
                ended(false);
            }
        }
    }

    /// <summary>
    /// At the app's exit: stops what plays, drops what waits, ends the thread and frees the clips. Called once off the
    /// dispatcher by the shutdown, and again as the app is disposed, which then does nothing; nothing starts the speaker
    /// after it.
    /// </summary>
    public void Dispose()
    {
        List<(Saying Saying, long QueuedAt)> dropped;
        bool wasRunning;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            wasRunning = _running;
            _running = false;
            dropped = [.. _queue];
            _queue.Clear();
            _current?.Cancel();
        }

        if (wasRunning)
        {
            Dropped(dropped);
            _wake.Set();
            _thread?.Join();
            _thread = null;
            _clips.Clear();
        }

        lock (_gate)
        {
            _quiet.Set();
        }

        _wake.Dispose();
        _quiet.Dispose();
    }

    /// <summary>Queues something to say; nothing while the queue is stopped, and a clip is then told it did not play.</summary>
    public void Say(Saying saying)
    {
        bool queued;
        lock (_gate)
        {
            queued = _running;
            if (queued)
            {
                _queue.Add((saying, time.GetTimestamp()));
                _quiet.Reset();
            }
        }

        if (!queued)
        {
            Dropped([(saying, 0)]);
            return;
        }

        _wake.Set();
    }

    /// <summary>
    /// A push-to-talk button pressed or released: while one is held nothing starts, and a press stops what plays at
    /// once, which is then dropped. True when a press found an answer of an exchange not yet ended playing or waiting,
    /// so that a "cancel" spoken in it is answered as one even when the exchange had ended of itself (docs/voice-llm.md
    /// "One Exchange").
    /// </summary>
    public bool Hold(bool held)
    {
        var cut = false;
        lock (_gate)
        {
            // A release the button's reader delivers after the exit finds nothing to wake.
            if (_disposed)
            {
                return false;
            }

            _held = held;
            if (held)
            {
                cut = (_playing is { } playing && IsLiveAnswer(playing)) || _queue.Exists(q => IsLiveAnswer(q.Saying));
                _current?.Cancel();
            }
        }

        // A release lets the queue go on.
        if (!held)
        {
            _wake.Set();
        }

        return cut;
    }

    /// <summary>
    /// Whether a saying is an answer whose exchange has not yet ended, so that it would still be spoken; a remark, which
    /// carries its exchange's token too, is none, since the player asked nothing.
    /// </summary>
    private static bool IsLiveAnswer(Saying saying) =>
        saying.Value is TextSaying { Priority: SpeechPriority.Answer, Exchange: { CanBeCanceled: true, IsCancellationRequested: false } };

    /// <summary>
    /// Whether a saying of <paramref name="priority"/> waits in the queue or plays, so that a moment never opens over an
    /// answer, a callout or a debrief (docs/voice-callouts.md "When He Never Speaks").
    /// </summary>
    public bool Busy(SpeechPriority priority)
    {
        lock (_gate)
        {
            return _sounding.Exists(s => s.Priority == priority) || _queue.Exists(q => q.Saying.Priority == priority);
        }
    }

    /// <summary>Waits until nothing plays or waits; false when it timed out. After the exit nothing plays.</summary>
    public bool WaitUntilQuiet(TimeSpan timeout)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return true;
            }
        }

        return _quiet.Wait(timeout);
    }

    private void Run()
    {
        while (true)
        {
            (Saying Saying, long QueuedAt)? next;
            CancellationToken token;
            lock (_gate)
            {
                if (!_running)
                {
                    return;
                }

                next = _held ? null : Take(SpeechPriority.Remark);
                if (next is null)
                {
                    if (_queue.Count == 0)
                    {
                        _quiet.Set();
                    }

                    token = CancellationToken.None;
                }
                else
                {
                    _current = new CancellationTokenSource();
                    token = _current.Token;
                }
            }

            if (next is not { } item)
            {
                if (_spoke)
                {
                    _spoke = false;
                    Finished?.Invoke();
                }

                _wake.WaitOne();
                continue;
            }

            try
            {
                Play(item.Saying, item.QueuedAt, token);
            }
            catch (OperationCanceledException)
            {
                log.Info($"What played was stopped by a press, and dropped: {Describe(item.Saying)}");
            }
            catch (AudioOutputException e)
            {
                log.Warning($"Playback failed: {e.Message}");
            }
            catch (Exception e)
            {
                // Any other failure ends only this saying, so that the queue goes on, as the dispatcher does (#208).
                log.Error($"Speaking failed, so this was dropped: {Describe(item.Saying)}", e);
            }
            finally
            {
                lock (_gate)
                {
                    _current?.Dispose();
                    _current = null;
                }
            }
        }
    }

    /// <summary>Takes the first of the most urgent sayings waiting, of <paramref name="lowest"/> priority or higher.</summary>
    private (Saying Saying, long QueuedAt)? Take(SpeechPriority lowest)
    {
        var best = -1;
        for (var i = 0; i < _queue.Count; i++)
        {
            if (_queue[i].Saying.Priority <= lowest && (best < 0 || _queue[i].Saying.Priority < _queue[best].Saying.Priority))
            {
                best = i;
            }
        }

        if (best < 0)
        {
            return null;
        }

        var taken = _queue[best];
        _queue.RemoveAt(best);
        return taken;
    }

    private void Play(Saying saying, long queuedAt, CancellationToken token)
    {
        if (saying.Value is TextSaying { Priority: SpeechPriority.Remark } remark && !RemarkStillDue(remark, queuedAt))
        {
            return;
        }

        // Read as each saying starts, so that the mode switched takes effect from the next.
        var silent = Silent;
        Action play = saying switch
        {
            ClipSaying clip => () => PlayClip(clip, queuedAt, silent, token),
            ToneSaying when silent => () => log.Info("The tone was not played, since the silent mode is on"),
            ToneSaying => () =>
            {
                PlaySamples(Tone.AtClipRate.Span, ClipFiles.SampleRate, token);
                log.Info("The tone played");
            },
            TextSaying text => () => Show(text, silent ? SilentVoice.Instance : voice, token),
        };
        Saying? outer;
        lock (_gate)
        {
            outer = _playing;
            _playing = saying;
            _sounding.Add(saying);
        }

        try
        {
            play();
        }
        finally
        {
            lock (_gate)
            {
                _playing = outer;
                _sounding.Remove(saying);
            }
        }
    }

    /// <summary>
    /// Whether a remark is still to be played, checked just before it plays as a callout is (docs/voice-callouts.md
    /// "When He Never Speaks"): dropped once it has waited 30 seconds, or when its condition is gone.
    /// </summary>
    private bool RemarkStillDue(TextSaying remark, long queuedAt)
    {
        if (time.GetElapsedTime(queuedAt) > RemarkWait)
        {
            log.Info("A remark was dropped, since it waited too long");
            return false;
        }

        if (remark.StillDue is { } due && !due())
        {
            log.Info("A remark was dropped, since its condition is gone");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Plays a clip, unless it is a callout that waited too long or whose condition is gone, and then tells its
    /// <see cref="ClipSaying.Ended"/> whether its own samples began to play, whether it ended, was cut off or failed.
    /// </summary>
    /// <param name="silent">
    /// Whether the silent mode is on, when the clip's words are shown for their reading time in place of its samples, and
    /// it counts as begun.
    /// </param>
    private void PlayClip(ClipSaying clip, long queuedAt, bool silent, CancellationToken token)
    {
        var began = false;
        try
        {
            if (clip.Priority == SpeechPriority.Callout && time.GetElapsedTime(queuedAt) > CalloutWait)
            {
                log.Info($"The callout {clip.Clip} was dropped, since it waited too long");
                return;
            }

            if (clip.StillDue is { } due && !due())
            {
                log.Info($"The clip {clip.Clip} was dropped, since its condition is gone");
                return;
            }

            if (silent)
            {
                // Begun, so that a question's confirmation is timed from the end of its reading time, as from a clip's.
                if (ClipTable.Find(clip.Clip) is { } found)
                {
                    began = true;
                    ClipStarted(clip, !token.IsCancellationRequested);
                    Hold(found.Words, token);
                }

                log.Info($"The clip {clip.Clip} was shown, since the silent mode is on");
                return;
            }

            if (Samples(clip.Clip) is not { } samples)
            {
                log.Info($"A system sound stood in for the clip {clip.Clip}");
                ClipStarted(clip, shown: true);
                standIn(clip.Clip);
                return;
            }

            began = true;

            // Not for a clip a press cut before it began, so that no line shows what was never heard.
            ClipStarted(clip, !token.IsCancellationRequested);
            PlaySamples(samples, ClipFiles.SampleRate, token);
            log.Info($"The clip {clip.Clip} played");
        }
        finally
        {
            clip.Ended?.Invoke(began);
        }
    }

    /// <summary>Raises <see cref="Started"/>, and owes <see cref="Finished"/> once the speaker goes quiet.</summary>
    private void LineStarted(SpokenLine line)
    {
        _spoke = true;
        Started?.Invoke(line);
    }

    /// <summary>Raises <see cref="Started"/> with a clip's words, a callout's as a callout's.</summary>
    private void ClipStarted(ClipSaying clip, bool shown)
    {
        if (shown && ClipTable.Find(clip.Clip) is { } found)
        {
            LineStarted(new SpokenLine(clip.Priority == SpeechPriority.Callout ? SpokenKind.Callout : SpokenKind.Clip, found.Words));
        }
    }

    /// <summary>A clip's samples, loaded once; null when it is missing or stale.</summary>
    private float[]? Samples(string name)
    {
        bool forget;
        lock (_gate)
        {
            forget = _forgetClips;
            _forgetClips = false;
        }

        if (forget)
        {
            _clips.Clear();
        }

        if (!_clips.TryGetValue(name, out var samples))
        {
            samples = ClipTable.Find(name) is null ? null : clips.Load(name);
            _clips[name] = samples;
        }

        return samples;
    }

    private void PlaySamples(ReadOnlySpan<float> samples, int rate, CancellationToken token)
    {
        using var stream = output.Open(rate);
        stream.Write(samples, token);
        stream.Drain(token);
    }

    /// <summary>
    /// Shows text sentence by sentence as written, handing each to <paramref name="sayer"/> and holding it for its
    /// reading time when that says nothing: an answer whose exchange has ended is dropped, a press stops it, and a
    /// debrief lets what is more urgent be shown between two of its sentences.
    /// </summary>
    private void Show(TextSaying text, ISpeechSynthesis sayer, CancellationToken token)
    {
        if (text.Exchange.IsCancellationRequested)
        {
            log.Info("An answer's text was dropped, since its exchange had ended");
            return;
        }

        var kind = KindOf(text);
        var shown = 0;
        var said = 0;
        foreach (var sentence in SpokenText.Sentences(text.Text))
        {
            var written = sentence.Trim();
            if (!written.Any(char.IsLetterOrDigit))
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            LineStarted(new SpokenLine(kind, written));
            if (shown == 0)
            {
                text.Begun?.Invoke();
            }

            // Plain text with GAME-13's characters taken out, so that nothing in it can change how it is said (CLOUD-11).
            if (sayer.Say(UnsafeCharacters.Remove(written), token))
            {
                said++;
            }
            else
            {
                Hold(written, token);
            }

            shown++;
            if (LetsIn(text) && Waiting(SpeechPriority.Callout))
            {
                PlayWaiting(token);
            }
        }

        log.Info(string.Create(CultureInfo.InvariantCulture, $"Showed {shown} sentences of {text.Priority} text, {said} of them said aloud"));
    }

    /// <summary>How a text's lines are shown: a remark's as an answer's (docs/voice-callouts.md "The Exchange").</summary>
    private static SpokenKind KindOf(TextSaying text) => text.Priority == SpeechPriority.Debrief ? SpokenKind.Debrief : SpokenKind.Answer;

    /// <summary>Whether a text lets an answer or a callout play between two of its sentences: a debrief and a remark do.</summary>
    private static bool LetsIn(TextSaying text) => text.Priority >= SpeechPriority.Debrief;

    /// <summary>
    /// Holds the speaker's thread for a line's reading time, 1.5 seconds and 0.3 seconds a word, so that the queue paces
    /// what is shown as it would pace what is heard. A press stops it.
    /// </summary>
    private void Hold(string line, CancellationToken token)
    {
        var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        Task.Delay(ReadingTime + (ReadingTimePerWord * words), time, token).GetAwaiter().GetResult();
    }

    /// <summary>Plays what waits that is more urgent than a debrief, between two sentences of a debrief or a remark.</summary>
    private void PlayWaiting(CancellationToken token)
    {
        while (true)
        {
            (Saying Saying, long QueuedAt)? next;
            lock (_gate)
            {
                next = Take(SpeechPriority.Callout);
            }

            if (next is not { } item)
            {
                return;
            }

            Play(item.Saying, item.QueuedAt, token);
        }
    }

    private bool Waiting(SpeechPriority lowest)
    {
        lock (_gate)
        {
            return _queue.Exists(q => q.Saying.Priority <= lowest);
        }
    }

    /// <summary>Sets whether a clip is missing, and says so when it changed.</summary>
    private void SetClipsMissing(bool missing)
    {
        lock (_gate)
        {
            if (_clipsMissing == missing)
            {
                return;
            }

            _clipsMissing = missing;
        }

        NotesChanged?.Invoke();
    }

    /// <summary>What the log may say of a saying: a clip's name, or the kind of text, never its words.</summary>
    private static string Describe(Saying saying) => saying switch
    {
        ClipSaying clip => $"the clip {clip.Clip}",
        ToneSaying => "the tone",
        TextSaying text => $"{text.Priority} text",
    };
}
