using System.Globalization;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;
using Mags.Voice.Recognition;

namespace Mags.Voice;

/// <summary>
/// Push-to-talk, started as voice loads with the app and disposed at its exit (docs/voice.md "Loading Voice",
/// docs/voice-listening.md "Push-to-Talk", "The Audio"). The microphone is open only while a picked button is held, for
/// at most 15 seconds (DATA-14); the samples go into one buffer in memory (DATA-18), and a clip long enough is handed
/// to the recogniser on a worker thread, after which the buffer is cleared. The recogniser's model is loaded at the
/// first start that gets that far and freed at the exit. The log names a press's mode and a clip's length, never a key,
/// a button or a sample (DATA-21).
/// </summary>
/// <remarks>
/// The reader's events arrive on its thread, the samples on the capture's, the limit on a timer's, and the start and
/// the exit on others, so that one lock guards the state. The capture is disposed outside it, since its thread may be
/// waiting on the lock with samples.
/// </remarks>
public sealed class PushToTalk : IDisposable
{
    /// <summary>A clip shorter than this is a button touched by mistake, and is dropped.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);

    private readonly IButtonReader _reader;
    private readonly IMicrophone _microphone;
    private readonly IChatMute _mute;
    private readonly IClipRecogniser _recogniser;
    private readonly TimeProvider _time;
    private readonly AppLog _log;
    private readonly Lock _gate = new();

    // Held by a start while it stops or starts the reader, and by the exit; never by the reader's, the capture's or the
    // timer's thread. _starting is held by a start throughout.
    private readonly Lock _lifecycle = new();
    private readonly Lock _starting = new();

    // Changed under the lock, and published whole to _published, which is read without it, so that the frames, the
    // tray's menu and the tools never wait on a press, whose microphone open can take seconds.
    private VoiceStatus _status = new VoiceLoading();
    private volatile PublishedStatus _published = new(new VoiceLoading());
    private ClipBuffer? _buffer;

    // Whether the recogniser's model is loaded, the reader reads the buttons, and the app is exiting.
    private bool _loaded;
    private bool _reading;
    private bool _disposed;

    // Whether a pick holds the buttons (Pause to Resume), and whether a start was asked for meanwhile.
    private bool _paused;
    private bool _startAsked;

    // The mode whose button is held, the only one listened to until it is released; null while none is.
    private PushToTalkMode? _held;

    // Whether Held last said a button is held.
    private bool _heldRaised;

    // The press being captured: its mode, its capture, its limit, and when it began and its first sample came.
    private PushToTalkMode? _capturing;
    private IDisposable? _capture;
    private ITimer? _limit;
    private long _pressedAt;
    private long _firstSampleAt;

    // Whether the last clip is still with the speech-to-text, which holds the buffer until it is done.
    private bool _recognising;

    // Whether a press is being ended outside the lock, so that a new press can't put the mute key down before the
    // ending one lets it up.
    private bool _ending;

    // The modes whose button's device is missing, and the problem the last press had, if any.
    private readonly HashSet<PushToTalkMode> _missing = [];
    private VoiceStatus? _pressProblem;

    /// <param name="recogniser">Loaded at the first start and freed at the exit; takes each clip on a worker thread.</param>
    public PushToTalk(IButtonReader reader, IMicrophone microphone, IChatMute mute, IClipRecogniser recogniser, TimeProvider time, AppLog log)
    {
        _reader = reader;
        _microphone = microphone;
        _mute = mute;
        _recogniser = recogniser;
        _time = time;
        _log = log;
    }

    /// <summary>Raised on any thread when <see cref="Status"/> changes.</summary>
    public event Action? StatusChanged;

    /// <summary>
    /// Raised on the reader's thread when a push-to-talk button comes to be held, with true, or is no longer held,
    /// with false, so that nothing is shown while one is (docs/voice-callouts.md "The Rules").
    /// </summary>
    public event Action<bool>? Held;

    /// <summary>
    /// Raised when a press comes to nothing that the player is told of: on the timer's thread for a clip cut at the
    /// limit, and on the reader's for a refused mute, after <see cref="Held"/> said the button is held, so that what
    /// the player hears waits for its release.
    /// </summary>
    public event Action<PressDropped>? Dropped;

    /// <summary>
    /// Raised on the reader's thread as a press starts listening, or as a private one is refused its mute key, after
    /// <see cref="Held"/>, with its mode and what the chat hears, so that the overlay shows it (docs/overlay.md "The
    /// Voice Panel"). A press ignored, or whose microphone failed, raises nothing.
    /// </summary>
    public event Action<PushToTalkMode, ChatHearing>? Listening;

    /// <summary>Voice's state, on any thread, without taking the lock.</summary>
    public VoiceStatus Status => _published.Status;

    /// <summary>
    /// Starts push-to-talk with the buttons picked: loads the recogniser's model and allocates the buffer the first time,
    /// and reads the buttons. Called again, for a retry after a failure or with other buttons, it first stops reading the
    /// buttons it read, ending a press, and keeps the model. With no button picked, or a problem with the model or the
    /// reader, the status says why. False when push-to-talk is not ready, as after <see cref="Dispose"/>.
    /// </summary>
    public bool Start(PushToTalkButtons buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);

        // One start at a time, so that the model is loaded once.
        lock (_starting)
        {
            // The reader is stopped and started under the lifecycle lock, which the exit takes too, so that the two
            // never run at once; the model loads outside it, so that the exit never waits for the load.
            lock (_lifecycle)
            {
                if (IsDisposed())
                {
                    return false;
                }

                // Raw Input is registered once per process, so nothing is read while a pick reads the buttons; the
                // start is owed until the pick ends.
                lock (_gate)
                {
                    if (_paused)
                    {
                        _startAsked = true;
                        _log.Info("Push-to-talk did not start, since a push-to-talk button is being picked");
                        return false;
                    }
                }

                StopReading();
                if (!buttons.Picked().Any())
                {
                    _log.Info("Push-to-talk did not start, since no push-to-talk button is picked");
                    lock (_gate)
                    {
                        SetStatus(new NoButtonPicked());
                    }

                    return false;
                }
            }

            if (!Load())
            {
                return false;
            }

            lock (_lifecycle)
            {
                return StartReading(buttons);
            }
        }
    }

    /// <summary>
    /// Stops reading the buttons for a pick (docs/voice-listening.md "Picking a Button"), since Raw Input is registered
    /// once per process: ends a press, letting the mute key up, and holds every start until <see cref="Resume"/>.
    /// Waits for a start under way. Whether the buttons were read, so that the app starts push-to-talk again after the
    /// pick; false after <see cref="Dispose"/>, when nothing changes.
    /// </summary>
    public bool Pause()
    {
        lock (_starting)
        {
            lock (_lifecycle)
            {
                bool reading;
                lock (_gate)
                {
                    if (_disposed)
                    {
                        return false;
                    }

                    _paused = true;
                    reading = _reading;
                }

                StopReading();
                return reading;
            }
        }
    }

    /// <summary>
    /// The pick ended: starts are taken again. Whether one was asked for while the pick held the buttons, so that the
    /// app makes it now. The reading is not started here, since the buttons may have changed.
    /// </summary>
    public bool Resume()
    {
        lock (_gate)
        {
            var asked = _startAsked;
            _paused = false;
            _startAsked = false;
            return asked;
        }
    }

    private bool IsDisposed()
    {
        lock (_gate)
        {
            return _disposed;
        }
    }

    private bool StartReading(PushToTalkButtons buttons)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            _missing.Clear();
            _pressProblem = null;
            _held = null;
            _reading = true;
            SetStatus(new VoiceReady());
        }

        try
        {
            _reader.Start(buttons, Changed);
        }
        catch (Exception e)
        {
            // Any failure, so that the status never says ready with no button read.
            _log.Error("Push-to-talk did not start, since the push-to-talk buttons can't be read", e);
            lock (_gate)
            {
                _reading = false;
                SetStatus(new ButtonsUnreadable());
            }

            // Whatever the reader set up before it failed is undone.
            _reader.StopReading();
            return false;
        }

        _log.Info("Voice is ready");
        return true;
    }

    /// <summary>
    /// At the app's exit: ends a press, closing the capture and letting the mute key up, stops reading the buttons, and
    /// frees the model and the buffer, without waiting for a clip being recognised, so that the shutdown's first step is
    /// never held up by it (docs/app.md "Shutting Down"). A press that comes meanwhile does nothing, and a second call
    /// does nothing.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        lock (_lifecycle)
        {
            Free();
        }
    }

    private void Free()
    {
        bool loaded;
        StopReading();
        lock (_gate)
        {
            loaded = _loaded;
            _loaded = false;
        }

        // The model is freed once a clip being recognised is done with it, and that clip's buffer is cleared by its
        // worker, since the clip is still in it.
        if (loaded)
        {
            _recogniser.Unload();
        }

        lock (_gate)
        {
            if (!_recognising)
            {
                _buffer?.Clear();
            }

            _buffer = null;
        }

        _log.Info("Push-to-talk stopped");
    }

    /// <summary>
    /// Loads the recogniser's model and allocates the buffer, once; the files are checked and the model loaded outside
    /// the lock, since it takes a moment. False, with the problem as the status, when it can't.
    /// </summary>
    private bool Load()
    {
        lock (_gate)
        {
            if (_loaded)
            {
                return true;
            }
        }

        if (_recogniser.Load() is { } problem)
        {
            lock (_gate)
            {
                SetStatus(problem);
            }

            return false;
        }

        lock (_gate)
        {
            if (!_disposed)
            {
                _loaded = true;
                _buffer = new ClipBuffer();
                return true;
            }
        }

        _recogniser.Unload();
        return false;
    }

    /// <summary>
    /// Stops reading the buttons, if they are read: ends a press, closing the capture and letting the mute key up, and
    /// says no button is held. The status is loading until a start or a failure says otherwise, so that a press that
    /// comes meanwhile does nothing.
    /// </summary>
    private void StopReading()
    {
        lock (_gate)
        {
            if (!_reading)
            {
                return;
            }

            _reading = false;

            // At the exit the status stays as it was, so that nothing offers to load voice while the app ends.
            if (!_disposed)
            {
                SetStatus(new VoiceLoading());
            }
        }

        End(cut: false, dropped: true);
        _reader.StopReading();
        lock (_gate)
        {
            _held = null;
        }

        RaiseHeld();
    }

    private void Changed(ButtonEvent change)
    {
        switch (change.Kind)
        {
            case ButtonEventKind.Pressed:
                var (dropped, hearing) = Press(change.Mode);
                RaiseHeld();
                if (hearing is { } chat)
                {
                    Listening?.Invoke(change.Mode, chat);
                }

                if (dropped is { } why)
                {
                    Dropped?.Invoke(why);
                }

                break;
            case ButtonEventKind.Released:
                Release(change.Mode);
                RaiseHeld();
                break;
            case ButtonEventKind.DeviceMissing:
                lock (_gate)
                {
                    _missing.Add(change.Mode);
                    _log.Info("A push-to-talk button's device is missing");
                    SetStatus(ReadyStatus());
                }

                break;
            case ButtonEventKind.DeviceBack:
                lock (_gate)
                {
                    _missing.Remove(change.Mode);
                    _log.Info("A push-to-talk button's device is back");
                    SetStatus(ReadyStatus());
                }

                break;
        }
    }

    /// <summary>
    /// Starts a press's capture: <see cref="PressDropped.CantMute"/> when the mute key kept it from starting, and what
    /// the chat hears when it listens or its mute key was refused.
    /// </summary>
    private (PressDropped? Dropped, ChatHearing? Hearing) Press(PushToTalkMode mode)
    {
        lock (_gate)
        {
            if (!_status.IsReady || _held is not null)
            {
                return (null, null);
            }

            _held = mode;
            if (_recognising || _ending || _buffer is not { } buffer)
            {
                _log.Info("A press was ignored, since the last clip is still being recognised");
                return (null, null);
            }

            // The mute key goes down before the microphone opens, so that the chat never hears the command's start.
            if (mode == PushToTalkMode.Private)
            {
                var outcome = _mute.Down();
                if (outcome != ChatMuteOutcome.Sent)
                {
                    _log.Info(outcome == ChatMuteOutcome.BoundInGame
                        ? "A private press opened no microphone, since the mute key is bound in the game"
                        : "A private press opened no microphone, since the mute key was refused");
                    PressProblem(outcome == ChatMuteOutcome.BoundInGame ? new MuteKeyBound() : new MuteKeyRefused());
                    return (PressDropped.CantMute, ChatHearing.NotMuted);
                }
            }

            _log.Info(mode == PushToTalkMode.Private ? "A private press, with the mute key sent" : "A shared press");
            buffer.Clear();
            _pressedAt = _time.GetTimestamp();
            _firstSampleAt = 0;
            try
            {
                _capture = _microphone.Open(Samples);
            }
            catch (MicrophoneException e)
            {
                _log.Warning(string.Create(CultureInfo.InvariantCulture, $"The microphone failed: error 0x{e.HResult:X8}"));
                if (mode == PushToTalkMode.Private)
                {
                    _mute.Up();
                }

                PressProblem(e.Denied ? new MicrophoneDenied() : new MicrophoneUnavailable());
                return (null, null);
            }

            _capturing = mode;
            _limit = _time.CreateTimer(_ => End(cut: true, dropped: false), null, ClipBuffer.Limit, Timeout.InfiniteTimeSpan);
            PressProblem(null);
            return (null, mode == PushToTalkMode.Private ? ChatHearing.Muted : ChatHearing.Open);
        }
    }

    private void Release(PushToTalkMode mode)
    {
        lock (_gate)
        {
            if (_held != mode)
            {
                return;
            }

            _held = null;
        }

        End(cut: false, dropped: false);
    }

    private void Samples(ReadOnlySpan<short> samples)
    {
        lock (_gate)
        {
            if (_capturing is null || _buffer is not { } buffer || samples.IsEmpty)
            {
                return;
            }

            if (_firstSampleAt == 0)
            {
                _firstSampleAt = _time.GetTimestamp();
            }

            buffer.Append(samples);
        }
    }

    /// <summary>
    /// Ends the press being captured, if one is: closes the microphone, then lets the mute key up, so that the chat
    /// never hears the command's end. A clip cut at the limit, one too short, or one ended as the reading stops is
    /// dropped, and the first raises <see cref="Dropped"/>; any other is handed to the speech-to-text.
    /// </summary>
    private void End(bool cut, bool dropped)
    {
        var releasedAt = _time.GetTimestamp();
        PushToTalkMode mode;
        IDisposable? capture;
        lock (_gate)
        {
            if (_capturing is not { } capturing)
            {
                return;
            }

            mode = capturing;
            capture = _capture;
            _capturing = null;
            _capture = null;
            _limit?.Dispose();
            _limit = null;
            _ending = true;
        }

        capture?.Dispose();
        if (mode == PushToTalkMode.Private)
        {
            _mute.Up();
        }

        var tooLong = false;
        lock (_gate)
        {
            _ending = false;
            if (_buffer is not { } buffer)
            {
                return;
            }

            var length = (long)buffer.Length.TotalMilliseconds;
            if (dropped)
            {
                buffer.Clear();
            }
            else if (cut)
            {
                _log.Info("A clip was cut at 15 s and dropped as too long");
                buffer.Clear();
                tooLong = true;
            }
            else if (buffer.Length < Shortest)
            {
                _log.Info(string.Create(CultureInfo.InvariantCulture, $"A clip of {length} ms was dropped as too short"));
                buffer.Clear();
            }
            else
            {
                var firstSample = (long)_time.GetElapsedTime(_pressedAt, _firstSampleAt).TotalMilliseconds;
                _log.Info(string.Create(CultureInfo.InvariantCulture, $"A clip of {length} ms, its first sample {firstSample} ms after the press"));
                _recognising = true;
                var clip = buffer.Clip;
                _ = Task.Run(() => Recognise(buffer, clip, releasedAt));
            }
        }

        // The button is still held at the cut, so that what the player hears waits for its release.
        if (tooLong)
        {
            Dropped?.Invoke(PressDropped.TooLong);
        }
    }

    private void Recognise(ClipBuffer buffer, ReadOnlyMemory<float> clip, long releasedAt)
    {
        try
        {
            _recogniser.Recognise(clip, releasedAt);
        }
        catch (Exception e)
        {
            _log.Error("Recognising a clip failed", e);
        }
        finally
        {
            lock (_gate)
            {
                buffer.Clear();
                _recognising = false;
            }
        }
    }

    /// <summary>Raises <see cref="Held"/> when whether a button is held has changed since it was last raised.</summary>
    private void RaiseHeld()
    {
        bool held;
        lock (_gate)
        {
            held = _held is not null;
            if (held == _heldRaised)
            {
                return;
            }

            _heldRaised = held;
        }

        Held?.Invoke(held);
    }

    private void PressProblem(VoiceStatus? problem)
    {
        _pressProblem = problem;
        SetStatus(ReadyStatus());
    }

    /// <summary>The status while push-to-talk is ready: a missing device before the last press's problem.</summary>
    private VoiceStatus ReadyStatus() =>
        !_status.IsReady ? _status :
        _missing.Count > 0 ? new ButtonDeviceMissing() :
        _pressProblem ?? new VoiceReady();

    private void SetStatus(VoiceStatus status)
    {
        // Each case's text is its own, so that the same text is the same status.
        if (string.Equals(status.Text, _status.Text, StringComparison.Ordinal))
        {
            return;
        }

        _status = status;
        _published = new PublishedStatus(status);
        StatusChanged?.Invoke();
    }

    /// <summary>The status as one reference, so that a reader without the lock never sees half of one.</summary>
    private sealed record PublishedStatus(VoiceStatus Status);
}
