using System.Globalization;
using Mags.Logging;
using Mags.Voice.Recognition;

namespace Mags.Voice.Speaking;

/// <summary>
/// The one queue everything the app says goes through, on a thread of its own from voice's load to the app's exit
/// (docs/voice-callouts.md "The Rules", docs/voice-speaking.md "The Speaking Voice"). One thing plays at a time: an answer first, then a callout, then a
/// debrief, then a remark, each of the last two letting an answer or a callout in between its sentences. Nothing starts while a push-to-talk button is held, and a
/// press stops what plays at once and drops it. A callout that waited 30 seconds, or whose condition is gone, is
/// dropped. Dynamic text is made ready (<see cref="SpokenText"/>), checked word by word against the voice's lexicons,
/// and spoken sentence by sentence as the voice makes it. The voice is loaded on a worker thread as the queue starts,
/// and freed only at the exit, since freeing it gives back none of its memory (docs/voice-speaking.md). A clip that is missing has a
/// Windows system sound stand in for it, and text the voice can't speak is not spoken. In the silent mode nothing plays:
/// each saying raises its lines and is held for their reading time, and the voice is not loaded (docs/voice.md "The
/// Silent Mode"). The log names clips and counts, never a word of the text (DATA-19).
/// </summary>
/// <param name="standIn">Plays the system sound that stands in for a missing clip, given the clip's name.</param>
/// <param name="spelledWords">
/// The list of the words spelled out, loaded with the voice and counted as each text is made ready; none keeps no list.
/// </param>
public sealed class Speaker(IAudioOutput output, ISynthesisLoader voiceLoader, ClipFiles clips, Action<string> standIn, TimeProvider time, AppLog log, SpelledWords? spelledWords = null) : IDisposable
{
    /// <summary>The longest a callout waits to play.</summary>
    public static readonly TimeSpan CalloutWait = TimeSpan.FromSeconds(30);

    /// <summary>The longest a remark waits to play, as a callout does, since it speaks of a moment that passes.</summary>
    public static readonly TimeSpan RemarkWait = TimeSpan.FromSeconds(30);

    /// <summary>A line's reading time in the silent mode, before its words' (docs/voice.md "The Silent Mode").</summary>
    public static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(1.5);

    /// <summary>What each word adds to a line's reading time in the silent mode.</summary>
    public static readonly TimeSpan ReadingTimePerWord = TimeSpan.FromSeconds(0.3);

    private readonly Lock _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEventSlim _quiet = new(true);
    private readonly List<(Saying Saying, long QueuedAt)> _queue = [];
    private readonly List<Work> _work = [];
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

    private ISpeechSynthesis? _voice;
    private Task<ISpeechSynthesis?>? _loading;

    private bool _clipsMissing;
    private bool _voiceMissing;
    private bool _silent;

    // Set by CheckAgain, so that the speaker's thread, which alone reads the clips' cache, forgets the clips it holds
    // before it next plays one, so that a clip made or made again meanwhile is read anew.
    private bool _forgetClips;

    // Read and written on the speaker's thread only: whether a line started since the speaker last went quiet.
    private bool _spoke;

    /// <summary>Raised on any thread when <see cref="ClipsMissing"/> or <see cref="VoiceMissing"/> changes.</summary>
    public event Action? NotesChanged;

    /// <summary>
    /// Raised on the speaker's thread as a line starts: a clip's words as its samples begin or a system sound stands in
    /// for it, and each sentence of dynamic text as the voice starts it, so that the overlay keeps in step with the
    /// speech (docs/overlay.md "The Voice Panel"). A saying dropped, and the test speech, raise nothing.
    /// </summary>
    public event Action<SpokenLine>? Started;

    /// <summary>
    /// Raised on the speaker's thread once nothing is left to say after a line <see cref="Started"/>: no saying is
    /// queued, whatever work is, or a button is held, so that the overlay's voice panel knows the speech has ended.
    /// </summary>
    public event Action? Finished;

    /// <summary>
    /// Raised on the load's thread once the speaking voice has loaded, so that a window is told the voice is held when
    /// the silent mode was switched on while it loaded.
    /// </summary>
    public event Action? Loaded;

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
    /// Whether the voice's files were missing at the start, or the voice failed to load, so that no text is spoken; false
    /// in the silent mode, which speaks no text.
    /// </summary>
    public bool VoiceMissing
    {
        get
        {
            lock (_gate)
            {
                return _voiceMissing && !_silent;
            }
        }
    }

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
    /// Whether the speaking voice is loaded, so that the clips can be made and the test speech spoken with it; false
    /// while it loads, or when it is missing or failed to load.
    /// </summary>
    public bool VoiceLoaded
    {
        get
        {
            lock (_gate)
            {
                return _voice is not null;
            }
        }
    }

    /// <summary>
    /// Makes the stale clips with the voice the speaker holds, on its thread, one clip at a time with what is to be
    /// said let in between, so that no second copy of the voice is loaded (docs/voice-speaking.md "The Clips").
    /// <paramref name="progress"/> hears the share made after each clip. A cancel stops after the clip being made, and a
    /// press does not stop it, since nothing plays. The clips made are forgotten from the speaker's cache, so that each
    /// plays anew.
    /// </summary>
    public Task<SpeakerWorkEnd> MakeClipsAsync(Action<double>? progress, CancellationToken cancellation)
    {
        ClipFiles.Making? making = null;
        return Queue(
            (voice, _) =>
            {
                making ??= clips.Begin();
                var made = making.MakeNext(voice);
                lock (_gate)
                {
                    _forgetClips = true;
                }

                if (made is null)
                {
                    return false;
                }

                progress?.Invoke(making.Made / (double)making.Count);
                return true;
            },
            stopsOnPress: false,
            cancellation);
    }

    /// <summary>
    /// Plays the clip "Say again." and then speaks <paramref name="text"/> with the voice the speaker holds, on its
    /// thread and the device it speaks on, as <c>voice test-speech</c> does. A cancel or a press stops it at once.
    /// </summary>
    public Task<SpeakerWorkEnd> TestSpeechAsync(string text, CancellationToken cancellation)
    {
        var part = 0;
        return Queue(
            (voice, token) =>
            {
                if (part++ == 0)
                {
                    PlayClip(new ClipSaying(ClipTable.SayAgain), time.GetTimestamp(), token, shown: false);
                    return true;
                }

                Speak(new TextSaying(text), voice, token, shown: false);
                return false;
            },
            stopsOnPress: true,
            cancellation);
    }

    /// <summary>
    /// Queues work done with the voice, a part at a time on the speaker's thread; its end, <see cref="SpeakerWorkEnd.Stopped"/>
    /// at once when the speaker is not running. Work that <paramref name="stopsOnPress"/> ends at a press, between two
    /// parts as within one, so that nothing of it plays once the player has pressed.
    /// </summary>
    private Task<SpeakerWorkEnd> Queue(Func<ISpeechSynthesis, CancellationToken, bool> part, bool stopsOnPress, CancellationToken cancellation)
    {
        // A cancel while it waits wakes the thread, which ends it before its next step.
        var registration = cancellation.Register(() =>
        {
            try
            {
                _wake.Set();
            }
            catch (ObjectDisposedException)
            {
                // The speaker has exited, which ended the work.
            }
        });
        var work = new Work(part, stopsOnPress, registration, cancellation);
        lock (_gate)
        {
            if (!_running)
            {
                work.End(SpeakerWorkEnd.Stopped);
                return work.Ended.Task;
            }

            _work.Add(work);
            _quiet.Reset();
        }

        _wake.Set();
        return work.Ended.Task;
    }

    /// <summary>
    /// Starts the queue's thread, as voice loads with the app, checks the clips and that the voice's files are there, and
    /// starts loading the voice when they are, so that the first text finds it ready, unless the silent mode is on
    /// (<see cref="SetSilent"/>), when it neither looks for the voice nor loads it. The queue then runs until the app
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

        SetNotes(stale.Count > 0, voiceMissing: null);
        if (!Silent)
        {
            LookForVoice();
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "Speaker" };
        _thread.Start();
    }

    /// <summary>
    /// Switches the silent mode (docs/voice.md "The Silent Mode"): nothing plays from the next saying, and each is shown
    /// for its reading time instead. Set before <see cref="Start"/>, so that the voice is not loaded while it is on.
    /// Switched on while the queue runs, a voice loaded stays loaded until the exit (docs/voice.md "Loading Voice"); switched off, the voice
    /// is looked for and loaded then, unless it is loaded or loading. Nothing after the exit.
    /// </summary>
    public void SetSilent(bool silent)
    {
        bool running;
        lock (_gate)
        {
            if (_disposed || _silent == silent)
            {
                return;
            }

            _silent = silent;
            running = _running;
        }

        log.Info(silent ? "The silent mode is on" : "The silent mode is off");
        if (running && !silent)
        {
            LookForVoice();
        }

        // The "no speaking voice" note shows only while the mode is off.
        NotesChanged?.Invoke();
    }

    /// <summary>
    /// Checks that the voice's files are there and starts loading it when they are and it is neither loaded nor
    /// loading, so that the first text finds it ready; nothing in the silent mode, which loads no voice.
    /// </summary>
    private void LookForVoice()
    {
        var voiceMissing = !voiceLoader.FilesPresent();
        bool changed;
        lock (_gate)
        {
            // In the same lock as the load's start, so that a load the exit overtakes is one it waits for.
            if (!_running || _disposed || _silent || _voice is not null || _loading is not null)
            {
                return;
            }

            changed = _voiceMissing != voiceMissing;
            _voiceMissing = voiceMissing;
            if (!voiceMissing)
            {
                _loading = Task.Run(LoadVoice);
            }
        }

        if (voiceMissing)
        {
            log.Info("The speaking voice's files are missing, so no answer or debrief can be spoken");
        }

        if (changed)
        {
            NotesChanged?.Invoke();
        }
    }

    /// <summary>
    /// Checks the clips and the voice's files again, as "Try voice again" and the end of the Voice Files page's
    /// downloads ask, so that what was placed while the app runs is taken up with no restart (docs/voice.md "Loading
    /// Voice"): it reads <c>clips.txt</c> again, forgets the clips it holds so that one made meanwhile plays, and
    /// starts loading the voice when its files have appeared and none is loaded or loading. A voice already loaded is
    /// never freed or loaded again (docs/voice.md "Loading Voice"). In the silent mode it checks only the clips, so that nothing loads the
    /// memory the mode saves. Nothing before the start or after the exit.
    /// </summary>
    public void CheckAgain()
    {
        bool silent;
        lock (_gate)
        {
            if (!_running || _disposed)
            {
                return;
            }

            _forgetClips = true;
            silent = _silent;
        }

        var stale = clips.Stale();
        log.Info(stale.Count > 0 ? $"Checked the clips again: still missing {string.Join(", ", stale.Select(c => c.Name))}" : "Checked the clips again: none is missing");
        if (silent)
        {
            SetNotes(stale.Count > 0, voiceMissing: null);
            return;
        }

        var filesPresent = voiceLoader.FilesPresent();
        bool changed;
        lock (_gate)
        {
            // In the same lock as the check, so that a load the exit overtakes is one it waits for, and the notes are
            // written with what the voice is at this moment: a load under way or started here says itself whether it
            // failed, so its note is left as it is. The silent mode switched on meanwhile starts no load.
            if (_disposed)
            {
                return;
            }

            var voiceMissing = _voice is null && (!filesPresent || _voiceMissing);
            changed = _clipsMissing != stale.Count > 0 || _voiceMissing != voiceMissing;
            _clipsMissing = stale.Count > 0;
            _voiceMissing = voiceMissing;
            if (_voice is null && _loading is null && filesPresent && !_silent)
            {
                _loading = Task.Run(LoadVoice);
                log.Info("The speaking voice's files are there, so it is loading");
            }
        }

        if (changed)
        {
            NotesChanged?.Invoke();
        }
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
    /// At the app's exit: stops what plays, drops what waits, ends the thread, waits for the voice's load and frees the
    /// voice and the clips. Called once off the dispatcher by the shutdown, since its waits can take seconds, and again
    /// as the app is disposed, which then does nothing; nothing starts the speaker after it.
    /// </summary>
    public void Dispose()
    {
        Task<ISpeechSynthesis?>? loading;
        List<(Saying Saying, long QueuedAt)> dropped;
        List<Work> work;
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
            work = [.. _work];
            _work.Clear();
            _current?.Cancel();
            loading = _loading;
        }

        if (wasRunning)
        {
            Dropped(dropped);
            _wake.Set();
            _thread?.Join();
            _thread = null;
            foreach (var stopped in work)
            {
                stopped.End(SpeakerWorkEnd.Stopped);
            }

            try
            {
                loading?.Wait();
            }
            catch (AggregateException e)
            {
                // A faulted load must not cut the shutdown's steps after this one short (#208).
                log.Error("Loading the speaking voice failed", e.InnerException ?? e);
            }

            FreeVoice();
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
        var stopped = false;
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
                foreach (var work in _work.Where(w => w.StopsOnPress))
                {
                    work.Pressed = true;
                    stopped = true;
                }
            }
        }

        // A release lets the queue go on; a press lets work it stopped end now rather than at the release.
        if (!held || stopped)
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
            Work? work = null;
            List<Work> cancelled;
            CancellationToken token;
            lock (_gate)
            {
                if (!_running)
                {
                    return;
                }

                // Work cancelled, or pressed over, while it waited ends before its next part.
                cancelled = _work.FindAll(w => w.Cancellation.IsCancellationRequested || w.Pressed);
                _work.RemoveAll(cancelled.Contains);

                // What is to be said goes before work, so that the clips' making never holds up an answer.
                next = _held ? null : Take(SpeechPriority.Remark);
                if (next is null && !_held && _work.Count > 0)
                {
                    work = _work[0];
                }

                if (next is null && work is null)
                {
                    if (_queue.Count == 0 && _work.Count == 0)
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

            foreach (var ended in cancelled)
            {
                ended.End(SpeakerWorkEnd.Cancelled);
            }

            // Nothing is left to say, whatever work waits, such as the clips' making, which says nothing the overlay shows.
            if (next is null && _spoke)
            {
                _spoke = false;
                Finished?.Invoke();
            }

            if (work is not null)
            {
                RunPart(work, token);
                continue;
            }

            if (next is not { } item)
            {
                if (cancelled.Count == 0)
                {
                    _wake.WaitOne();
                }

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

    /// <summary>
    /// Runs one step of <paramref name="work"/> with the voice, stopped by a cancel of its own or by
    /// <paramref name="press"/>, and ends it when that was its last, it was stopped, or it failed. A failure is logged by
    /// its type, and the queue goes on.
    /// </summary>
    private void RunPart(Work work, CancellationToken press)
    {
        SpeakerWorkEnd? end = null;
        try
        {
            ISpeechSynthesis? voice;
            lock (_gate)
            {
                voice = _voice;
            }

            if (voice is null)
            {
                end = SpeakerWorkEnd.NoVoice;
            }
            else
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(press, work.Cancellation);
                if (!work.Part(voice, stop.Token))
                {
                    end = SpeakerWorkEnd.Done;
                }
            }
        }
        catch (OperationCanceledException)
        {
            log.Info("Work with the speaking voice was stopped");
            end = SpeakerWorkEnd.Cancelled;
        }
        catch (AudioOutputException e)
        {
            log.Warning($"Playback failed: {e.Message}");
            end = SpeakerWorkEnd.Failed;
        }
        catch (Exception e)
        {
            log.Error("Work with the speaking voice failed", e);
            end = SpeakerWorkEnd.Failed;
        }
        finally
        {
            lock (_gate)
            {
                _current?.Dispose();
                _current = null;
            }
        }

        if (end is { } ended)
        {
            lock (_gate)
            {
                _work.Remove(work);
            }

            work.End(ended);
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
            ClipSaying clip => () => PlayClip(clip, queuedAt, token, silent: silent),
            ToneSaying when silent => () => log.Info("The tone was not played, since the silent mode is on"),
            ToneSaying => () =>
            {
                PlaySamples(Tone.AtClipRate.Span, ClipFiles.SampleRate, token);
                log.Info("The tone played");
            },
            TextSaying text when silent => () => Show(text, "the silent mode is on", token),
            TextSaying text => () => Speak(text, token),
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
    /// <param name="shown">Whether <see cref="Started"/> is raised for it: false for the test speech.</param>
    /// <param name="silent">
    /// Whether the silent mode is on, when the clip's words are shown for their reading time in place of its samples, and
    /// it counts as begun.
    /// </param>
    private void PlayClip(ClipSaying clip, long queuedAt, CancellationToken token, bool shown = true, bool silent = false)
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
                    ClipStarted(clip, shown && !token.IsCancellationRequested);
                    Hold(found.Words, token);
                }

                log.Info($"The clip {clip.Clip} was shown, since the silent mode is on");
                return;
            }

            if (Samples(clip.Clip) is not { } samples)
            {
                log.Info($"A system sound stood in for the clip {clip.Clip}");
                ClipStarted(clip, shown);
                standIn(clip.Clip);
                return;
            }

            began = true;

            // Not for a clip a press cut before it began, so that no line shows what was never heard.
            ClipStarted(clip, shown && !token.IsCancellationRequested);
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
    /// Speaks text sentence by sentence as the voice makes it, so that the first is heard while the rest is made. A
    /// debrief lets what is more urgent play between two of its sentences, and then goes on.
    /// </summary>
    private void Speak(TextSaying text, CancellationToken token)
    {
        if (text.Exchange.IsCancellationRequested)
        {
            log.Info("An answer's text was dropped, since its exchange had ended");
            return;
        }

        // Without the voice, the text is shown as the silent mode shows it, so that an answer is never lost unseen.
        if (Voice() is not { } voice)
        {
            Show(text, "the speaking voice is not there", token);
            return;
        }

        Speak(text, voice, token);
    }

    /// <summary>Speaks text with <paramref name="voice"/>, as <see cref="Speak(TextSaying, CancellationToken)"/> does once it has the voice.</summary>
    /// <param name="shown">Whether <see cref="Started"/> is raised for each sentence: false for the test speech.</param>
    private void Speak(TextSaying text, ISpeechSynthesis voice, CancellationToken token, bool shown = true)
    {
        // Split as written, before the figures are words and unknown words spelled out, so that "No. 41,000" and
        // "Sr." end no sentence here, as they end none in the number check. The sentence as written is the one shown.
        var written = SpokenText.Sentences(text.Text);
        var ready = written.Select(SpokenText.ForVoice).ToList();
        var spelled = 0;
        var sentences = new List<(string Written, string Prepared)>(ready.Count);
        for (var i = 0; i < ready.Count; i++)
        {
            var prepared = voice.Words.Prepare(ready[i], out var spelledIn);
            spelled += spelledIn;
            if (Lexicon.HasWord(prepared))
            {
                sentences.Add((written[i].Trim(), prepared));
            }
        }

        try
        {
            SpeakSentences(text, voice, sentences, spelled, shown, token);
        }
        finally
        {
            // Once the text has been spoken or cut off, so that the file's write never holds up the first sentence;
            // only a text with a word spelled out is split again, so that the rest costs nothing more.
            if (spelled > 0)
            {
                spelledWords?.Add(ready.SelectMany(voice.Words.Unknown));
            }
        }
    }

    private void SpeakSentences(TextSaying text, ISpeechSynthesis voice, List<(string Written, string Prepared)> sentences, int spelled, bool shown, CancellationToken token)
    {
        var start = time.GetTimestamp();
        var kind = KindOf(text);
        var heard = false;
        using (var stream = output.Open(voice.SampleRate))
        {
            foreach (var (written, prepared) in sentences)
            {
                // Raised with the sentence's first samples, so that the line shows as it is heard, and never for one
                // cut off before it began.
                var begun = !shown;
                voice.Speak(prepared, chunk =>
                {
                    if (token.IsCancellationRequested)
                    {
                        return false;
                    }

                    if (!begun)
                    {
                        begun = true;
                        LineStarted(new SpokenLine(kind, written));
                        if (!heard)
                        {
                            heard = true;
                            text.Begun?.Invoke();
                        }
                    }

                    stream.Write(chunk, token);
                    return true;
                });
                token.ThrowIfCancellationRequested();
                if (LetsIn(text) && Waiting(SpeechPriority.Callout))
                {
                    stream.Drain(token);
                    PlayWaiting(token);
                }
            }

            stream.Drain(token);
        }

        log.Info(string.Create(CultureInfo.InvariantCulture, $"Spoke {sentences.Count} sentences of {text.Priority} text in {(long)time.GetElapsedTime(start).TotalMilliseconds} ms, {spelled} words spelled out"));
    }

    /// <summary>
    /// Shows text sentence by sentence in the silent mode, or without the voice, as written, each for its reading time,
    /// as <see cref="Speak(TextSaying, CancellationToken)"/> speaks it: an answer whose exchange has ended is dropped, a
    /// press stops it, and a debrief lets what is more urgent be shown between two of its sentences.
    /// </summary>
    /// <param name="why">Why it is shown and not spoken, for the log's line.</param>
    private void Show(TextSaying text, string why, CancellationToken token)
    {
        if (text.Exchange.IsCancellationRequested)
        {
            log.Info("An answer's text was dropped, since its exchange had ended");
            return;
        }

        var kind = KindOf(text);
        var shown = 0;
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

            Hold(written, token);
            shown++;
            if (LetsIn(text) && Waiting(SpeechPriority.Callout))
            {
                PlayWaiting(token);
            }
        }

        log.Info(string.Create(CultureInfo.InvariantCulture, $"Showed {shown} sentences of {text.Priority} text, since {why}"));
    }

    /// <summary>How a text's lines are shown: a remark's as an answer's (docs/voice-callouts.md "The Exchange").</summary>
    private static SpokenKind KindOf(TextSaying text) => text.Priority == SpeechPriority.Debrief ? SpokenKind.Debrief : SpokenKind.Answer;

    /// <summary>Whether a text lets an answer or a callout play between two of its sentences: a debrief and a remark do.</summary>
    private static bool LetsIn(TextSaying text) => text.Priority >= SpeechPriority.Debrief;

    /// <summary>
    /// Holds the speaker's thread for a line's reading time in the silent mode, 1.5 seconds and 0.3 seconds a word, so
    /// that the queue paces what is shown as it paces what is heard. A press stops it.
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

    /// <summary>
    /// The voice, waiting for it while it loads; loaded again when it could not be at the start, so that a file the
    /// player has placed since is found. Null when it can't be.
    /// </summary>
    private ISpeechSynthesis? Voice()
    {
        Task<ISpeechSynthesis?> loading;
        lock (_gate)
        {
            if (_voice is { } voice)
            {
                return voice;
            }

            loading = _loading ??= Task.Run(LoadVoice);
        }

        return loading.GetAwaiter().GetResult();
    }

    private ISpeechSynthesis? LoadVoice()
    {
        var start = time.GetTimestamp();
        ISpeechSynthesis? voice = null;
        try
        {
            voice = voiceLoader.Load();
        }
        catch (SpeechLoadException e)
        {
            log.Warning($"The speaking voice can't be loaded: {e.Message}");
        }
        catch (Exception e)
        {
            // Any other failure leaves the voice missing too, so that the load never faults and Dispose never throws.
            log.Error("The speaking voice failed to load", e);
        }

        if (voice is not null && spelledWords is not null)
        {
            // Before the voice is handed out, so that no text is counted before the list is read.
            try
            {
                spelledWords.Load(voice.Words);
            }
            catch (Exception e)
            {
                // A list that can't be loaded never costs the voice.
                log.Error("The list of words spelled out failed to load", e);
            }
        }

        bool running;
        lock (_gate)
        {
            running = _running;
            _loading = null;
            if (running)
            {
                _voice = voice;
            }
        }

        if (!running)
        {
            voice?.Dispose();
            return null;
        }

        SetNotes(clipsMissing: null, voiceMissing: voice is null);
        if (voice is not null)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"The speaking voice loaded in {(long)time.GetElapsedTime(start).TotalMilliseconds} ms"));
            Loaded?.Invoke();
        }

        return voice;
    }

    private void FreeVoice()
    {
        ISpeechSynthesis? voice;
        lock (_gate)
        {
            voice = _voice;
            _voice = null;
        }

        if (voice is not null)
        {
            voice.Dispose();
            log.Info("The speaking voice was freed");
        }
    }

    /// <summary>Sets the notes given, and leaves one given as null as it is, so that a load writes only the voice's.</summary>
    private void SetNotes(bool? clipsMissing, bool? voiceMissing)
    {
        lock (_gate)
        {
            var clips = clipsMissing ?? _clipsMissing;
            var voice = voiceMissing ?? _voiceMissing;
            if (_clipsMissing == clips && _voiceMissing == voice)
            {
                return;
            }

            _clipsMissing = clips;
            _voiceMissing = voice;
        }

        NotesChanged?.Invoke();
    }

    /// <summary>
    /// Work done with the voice on the speaker's thread, a step at a time: a step returns whether another is to come.
    /// Its end is set once.
    /// </summary>
    private sealed class Work(Func<ISpeechSynthesis, CancellationToken, bool> part, bool stopsOnPress, CancellationTokenRegistration registration, CancellationToken cancellation)
    {
        public Func<ISpeechSynthesis, CancellationToken, bool> Part => part;

        public bool StopsOnPress => stopsOnPress;

        /// <summary>Set under the speaker's lock when a press came while it waited for its next part.</summary>
        public bool Pressed { get; set; }

        public CancellationToken Cancellation => cancellation;

        public TaskCompletionSource<SpeakerWorkEnd> Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void End(SpeakerWorkEnd end)
        {
            registration.Dispose();
            Ended.TrySetResult(end);
        }
    }

    /// <summary>What the log may say of a saying: a clip's name, or the kind of text, never its words.</summary>
    private static string Describe(Saying saying) => saying switch
    {
        ClipSaying clip => $"the clip {clip.Clip}",
        ToneSaying => "the tone",
        TextSaying text => $"{text.Priority} text",
    };
}
