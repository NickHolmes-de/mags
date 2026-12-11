using Mags.Game.Input;
using Mags.Keys;
using Mags.Voice;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;

namespace Mags.Tests.Voice;

/// <summary>Stands in for Raw Input: a test raises the buttons' events itself.</summary>
internal sealed class FakeButtonReader : IButtonReader
{
    private Action<ButtonEvent>? _changed;

    public PushToTalkButtons? Buttons { get; private set; }

    public int Starts { get; private set; }

    public bool Reading => _changed is not null;

    public bool FailToStart { get; set; }

    /// <summary>Whether the start fails after it has set up its reading, as Raw Input's window that can't register does.</summary>
    public bool FailPartWay { get; set; }

    public void Start(PushToTalkButtons buttons, Action<ButtonEvent> changed)
    {
        if (FailToStart)
        {
            throw new System.ComponentModel.Win32Exception(5);
        }

        Buttons = buttons;
        Starts++;
        _changed = changed;
        if (FailPartWay)
        {
            throw new System.ComponentModel.Win32Exception(5);
        }
    }

    /// <summary>Whether stopping fails, as a reader whose thread Windows refuses to end would.</summary>
    public bool FailToStop { get; set; }

    public void StopReading()
    {
        _changed = null;
        if (FailToStop)
        {
            throw new InvalidOperationException("stuck");
        }
    }

    /// <summary>Raises an event, as the reader's thread would; nothing while the reader is stopped.</summary>
    public void Raise(PushToTalkMode mode, ButtonEventKind kind) => _changed?.Invoke(new ButtonEvent(mode, kind));
}

/// <summary>
/// Stands in for Raw Input's pick: a test presses a button while one waits, which is taken only while the pick's
/// predicate says presses are; a button's name is its key's or controller's own text.
/// </summary>
internal sealed class FakeButtonPicker : IButtonPicker
{
    private readonly Lock _gate = new();
    private TaskCompletionSource<PickedButton?>? _pick;
    private Func<bool>? _taking;

    /// <summary>The wait the last pick was given.</summary>
    public TimeSpan Waited { get; private set; }

    /// <summary>Whether a pick waits for a press.</summary>
    public bool Waiting
    {
        get
        {
            lock (_gate)
            {
                return _pick is not null;
            }
        }
    }

    public async Task<PickedButton?> PickAsync(TimeSpan wait, Func<bool> taking, CancellationToken cancellation)
    {
        var pick = new TaskCompletionSource<PickedButton?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            Waited = wait;
            _pick = pick;
            _taking = taking;
        }

        try
        {
            return await pick.Task.WaitAsync(cancellation);
        }
        finally
        {
            lock (_gate)
            {
                _pick = null;
                _taking = null;
            }
        }
    }

    /// <summary>Presses <paramref name="button"/>: whether the pick waiting took it, as one does only while presses are taken.</summary>
    public bool Press(PushToTalkButton button, string name)
    {
        lock (_gate)
        {
            return _pick is { } pick && _taking!() && pick.TrySetResult(new PickedButton(button, name));
        }
    }

    /// <summary>Ends the pick waiting with nothing pressed, as its 10 seconds running out does.</summary>
    public void TimeOut()
    {
        lock (_gate)
        {
            _pick?.TrySetResult(null);
        }
    }

    public string Name(PushToTalkButton button) => button switch
    {
        KeyButton key => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"key {key.ScanCode:X2}"),
        ControllerButton controller => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"button {controller.Usage}"),
    };
}

/// <summary>Stands in for WASAPI: a test hands the open capture its samples.</summary>
internal sealed class FakeMicrophone : IMicrophone
{
    private SamplesHandler? _samples;
    // Written on the app's dispatcher and read by the test's polls.
    private volatile bool _pickedMissing;
    private volatile string? _used;

    /// <summary>The device the app picked last; null for Windows' default.</summary>
    public string? Used => _used;

    public bool PickedMissing
    {
        get => _pickedMissing;
        set
        {
            if (_pickedMissing != value)
            {
                _pickedMissing = value;
                PickedMissingChanged?.Invoke();
            }
        }
    }

    public event Action? PickedMissingChanged;

    public void Use(string? device)
    {
        if (device != _used)
        {
            _used = device;
            PickedMissing = false;
        }
    }

    public int Opens { get; private set; }

    public bool IsOpen => _samples is not null;

    /// <summary>The error the next open fails with; null for none.</summary>
    public MicrophoneException? Failure { get; set; }

    /// <summary>What happened to the microphone and the mute key, in order, shared with <see cref="FakeChatMute"/>.</summary>
    public List<string>? Order { get; set; }

    /// <summary>Called as the microphone opens, so that a test can hold the open, as a headset slow to wake does.</summary>
    public Action? Opening { get; set; }

    public IDisposable Open(SamplesHandler samples)
    {
        if (Failure is { } failure)
        {
            throw failure;
        }

        Opening?.Invoke();
        Opens++;
        _samples = samples;
        Order?.Add("microphone open");
        return new Capture(this);
    }

    /// <summary>Delivers <paramref name="count"/> samples of <paramref name="value"/>, as the capture's thread would.</summary>
    public void Deliver(int count, short value = 1000)
    {
        var samples = new short[count];
        Array.Fill(samples, value);
        _samples?.Invoke(samples);
    }

    private sealed class Capture(FakeMicrophone microphone) : IDisposable
    {
        public void Dispose()
        {
            microphone._samples = null;
            microphone.Order?.Add("microphone closed");
        }
    }
}

/// <summary>Stands in for the mute key.</summary>
internal sealed class FakeChatMute : IChatMute
{
    public ChatMuteOutcome Outcome { get; set; } = ChatMuteOutcome.Sent;

    public bool IsDown { get; private set; }

    public List<string>? Order { get; set; }

    public ChatMuteOutcome Down()
    {
        if (Outcome == ChatMuteOutcome.Sent)
        {
            IsDown = true;
            Order?.Add("mute down");
        }

        return Outcome;
    }

    public void Up()
    {
        if (IsDown)
        {
            IsDown = false;
            Order?.Add("mute up");
        }
    }
}

/// <summary>Stands in for <c>whisper.cpp</c>: gives made-up text for each clip, in order.</summary>
internal sealed class FakeSpeechToText : ISpeechToText
{
    public Queue<string> Texts { get; } = new();

    public int Clips { get; private set; }

    public bool Disposed { get; private set; }

    /// <summary>Called as a clip is transcribed, so that a test can act while the clip is with the model.</summary>
    public Action? Transcribing { get; set; }

    /// <summary>The prompt each later clip is heard under; the app's own until one is given.</summary>
    public string Prompt { get; private set; } = PhraseTable.Prompt;

    /// <summary>The prompt each clip was heard under, in order.</summary>
    public List<string> PromptsHeard { get; } = [];

    /// <summary>Counted in words, so that a test can tell what fits.</summary>
    public int PromptLimit { get; set; } = 224;

    public int Tokens(string prompt) => prompt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>Whether the next prompt given fails, once.</summary>
    public bool FailPrompt { get; set; }

    public void UsePrompt(string prompt)
    {
        if (FailPrompt)
        {
            FailPrompt = false;
            throw new InvalidOperationException("the prompt failed");
        }

        Prompt = prompt;
    }

    public string Transcribe(ReadOnlySpan<float> samples)
    {
        Clips++;
        PromptsHeard.Add(Prompt);
        Transcribing?.Invoke();
        return Texts.TryDequeue(out var text) ? text : string.Empty;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>Stands in for the files' check and the model's load.</summary>
internal sealed class FakeSpeechLoader : ISpeechLoader
{
    public FakeSpeechToText Speech { get; private set; } = new();

    public int Loads { get; private set; }

    /// <summary>The problem the next load fails with; null for none.</summary>
    public SpeechProblem? Problem { get; set; }

    public ISpeechToText Load()
    {
        if (Problem is { } problem)
        {
            throw new SpeechLoadException(problem, "ggml-base.en.bin is missing");
        }

        Loads++;
        Speech = new FakeSpeechToText();
        return Speech;
    }
}

/// <summary>Stands in for the recogniser in <see cref="PushToTalk"/>'s tests: keeps each clip it is handed.</summary>
internal sealed class FakeClipRecogniser : IClipRecogniser
{
    private readonly TaskCompletionSource<float[]> _clip = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The first clip handed over.</summary>
    public Task<float[]> Clip => _clip.Task;

    /// <summary>The problem the next load reports; null for none.</summary>
    public VoiceStatus? Problem { get; set; }

    public bool Loaded { get; private set; }

    /// <summary>How many loads succeeded.</summary>
    public int Loads { get; private set; }

    public VoiceStatus? Load()
    {
        Loaded = Problem is null;
        if (Loaded)
        {
            Loads++;
        }

        return Problem;
    }

    public void Recognise(ReadOnlyMemory<float> clip, long releasedAt) => _clip.TrySetResult(clip.ToArray());

    public void Unload() => Loaded = false;
}

/// <summary>Stands in for Windows' Credential Manager.</summary>
internal sealed class FakeKeyStore : IKeyStore
{
    public Dictionary<string, string> Keys { get; } = [];

    /// <summary>The error every call fails with; null for none.</summary>
    public int? Failure { get; set; }

    public bool Has(string service) => Fail("CredReadW") || Keys.ContainsKey(service);

    /// <summary>How many times a key was read, so that a test sees the settings window never reads one.</summary>
    public int Reads { get; private set; }

    public string? Read(string service)
    {
        Reads++;
        return Fail("CredReadW") ? null : Keys.GetValueOrDefault(service);
    }

    public void Write(string service, ReadOnlySpan<char> key)
    {
        Fail("CredWriteW");
        Keys[service] = key.ToString();
    }

    public bool Remove(string service) => Fail("CredDeleteW") || Keys.Remove(service);

    private bool Fail(string call) => Failure is { } error ? throw new KeyStoreException(call, error) : false;
}

/// <summary>Stands in for <c>SendInput</c>, keeping each step sent.</summary>
internal sealed class FakeGameKeyboard : IGameKeyboard
{
    public List<InputStep> Sent { get; } = [];

    public bool Refuse { get; set; }

    /// <summary>Whether the game's window has the focus.</summary>
    public bool HasFocus { get; set; } = true;

    public bool GameHasFocus() => HasFocus;

    public bool Send(ReadOnlySpan<InputStep> steps)
    {
        if (Refuse)
        {
            return false;
        }

        Sent.AddRange(steps);
        return true;
    }
}

/// <summary>A clock whose timers fire only when a test fires them.</summary>
internal sealed class TimerTime : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;

    /// <summary>The time of day the clock gives, in UTC as its local time; the PC's own when not set.</summary>
    public DateTimeOffset? Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now ?? base.GetUtcNow();

    public override TimeZoneInfo LocalTimeZone => Now is null ? base.LocalTimeZone : TimeZoneInfo.Utc;

    /// <summary>When the last timer created was due.</summary>
    public TimeSpan LastDue { get; private set; }

    /// <summary>The timers not disposed.</summary>
    public int Pending
    {
        get
        {
            lock (_timers)
            {
                return _timers.Count(t => !t.Disposed);
            }
        }
    }

    /// <summary>When each timer created was due, in the order created.</summary>
    public IReadOnlyList<TimeSpan> Dues
    {
        get
        {
            lock (_timers)
            {
                return [.. _dues];
            }
        }
    }

    private readonly List<TimeSpan> _dues = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        LastDue = dueTime;
        var timer = new FakeTimer(callback, state);
        lock (_timers)
        {
            _timers.Add(timer);
            _dues.Add(dueTime);
        }

        return timer;
    }

    /// <summary>Fires every timer not disposed.</summary>
    public void FireAll()
    {
        FakeTimer[] timers;
        lock (_timers)
        {
            timers = [.. _timers.Where(t => !t.Disposed)];
        }

        foreach (var timer in timers)
        {
            timer.Fire();
        }
    }

    private sealed class FakeTimer(TimerCallback callback, object? state) : ITimer
    {
        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;

        public void Fire() => callback(state);

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
