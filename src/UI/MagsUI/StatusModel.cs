using System.ComponentModel;
using Mags.Protocol;
using MagsUI.Link;

namespace MagsUI;

/// <summary>
/// What the window shows, which it binds to with compiled bindings: the link's sentence, and the settings as the
/// background app last sent them: the Callouts, Debriefs, Remarks, Silent Mode, Start with Windows and Overlay switches, and the game's folder with a note on
/// why it is not used. The settings can be changed only while the app's state is known.
/// </summary>
internal sealed class StatusModel : INotifyPropertyChanged
{
    /// <summary>What the folder's line says while none is set.</summary>
    public const string NoGameFolder = "Not set: the running game's folder is used, or LIVE in the default install folder.";

    /// <summary>What the note says when a folder picked or cleared did not reach the app.</summary>
    public const string NotSent = "The background app was not reached, so the folder was not changed.";

    /// <summary>What the note says when the folder dialog failed.</summary>
    public const string PickFailed = "The folder dialog could not be opened, so the folder was not changed.";

    /// <summary>What the Silent Mode switch says while the overlay's switch is off.</summary>
    public const string OverlayOffNote = "The overlay is off, so nothing Mags says is seen or heard. Switch it on in General.";

    /// <summary>What the Silent Mode switch says while the speaking voice stays loaded.</summary>
    public const string VoiceHeldNote = "The voice's memory is freed at the next start.";

    private string _status = new LinkState(new Reaching()).Text;
    private bool _linkDown;
    private bool _known;
    private bool _calloutsOn;
    private bool _debriefsOn;
    private bool _remarksOn;
    private bool _startWithWindows;
    private bool _overlay;
    private bool _silentMode;
    private bool _voiceHeld;
    private string? _gameFolder;
    private string _gameFolderNote = "";
    private string? _privateButton;
    private string? _sharedButton;

    // Why the last pick was not kept, until the folder changes.
    private string _pickNote = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the player flips the Callouts switch, with the state they asked for.</summary>
    public event Action<bool>? CalloutsRequested;

    /// <summary>Raised when the player flips the Debriefs switch, with the state they asked for.</summary>
    public event Action<bool>? DebriefsRequested;

    /// <summary>Raised when the player flips the Remarks switch, with the state they asked for.</summary>
    public event Action<bool>? RemarksRequested;

    /// <summary>Raised when the player flips the Silent Mode switch, with the state they asked for.</summary>
    public event Action<bool>? SilentModeRequested;

    /// <summary>Raised when the player flips the Start with Windows switch, with the state they asked for.</summary>
    public event Action<bool>? StartWithWindowsRequested;

    /// <summary>Raised when the player flips the Overlay switch, with the state they asked for.</summary>
    public event Action<bool>? OverlayRequested;

    /// <summary>The sentence that says whether the window reached the background app.</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value, nameof(Status));
    }

    /// <summary>Whether the window can't reach the background app, so that the link's banner shows on every page.</summary>
    public bool LinkDown
    {
        get => _linkDown;
        private set => Set(ref _linkDown, value, nameof(LinkDown));
    }

    /// <summary>Shows the link's state: its sentence, and the banner while it is down.</summary>
    public void ShowLink(LinkState state)
    {
        Status = state.Text;
        LinkDown = state.IsDown;
    }

    /// <summary>Whether the app has sent the settings' state since the window last connected.</summary>
    public bool Known
    {
        get => _known;
        private set => Set(ref _known, value, nameof(Known));
    }

    /// <summary>
    /// The Callouts switch: set by the binding when the player flips it, which asks the app for the change. The switch
    /// then shows what the app answers it wrote (<see cref="Show"/>).
    /// </summary>
    public bool CalloutsOn
    {
        get => _calloutsOn;
        set
        {
            if (Set(ref _calloutsOn, value, nameof(CalloutsOn)))
            {
                CalloutsRequested?.Invoke(value);
            }
        }
    }

    /// <summary>The Debriefs switch, as <see cref="CalloutsOn"/> is.</summary>
    public bool DebriefsOn
    {
        get => _debriefsOn;
        set
        {
            if (Set(ref _debriefsOn, value, nameof(DebriefsOn)))
            {
                DebriefsRequested?.Invoke(value);
            }
        }
    }

    /// <summary>The Remarks switch, for Mags's remarks at moments, as <see cref="CalloutsOn"/> is.</summary>
    public bool RemarksOn
    {
        get => _remarksOn;
        set
        {
            if (Set(ref _remarksOn, value, nameof(RemarksOn)))
            {
                RemarksRequested?.Invoke(value);
            }
        }
    }

    /// <summary>The Silent Mode switch, as <see cref="CalloutsOn"/> is (docs/voice.md "The Silent Mode").</summary>
    public bool SilentMode
    {
        get => _silentMode;
        set
        {
            if (Set(ref _silentMode, value, nameof(SilentMode)))
            {
                Raise(nameof(SilentModeNote));
                SilentModeRequested?.Invoke(value);
            }
        }
    }

    /// <summary>
    /// What the Silent Mode switch says while it is on: that nothing is seen either while the overlay is off, and that
    /// the speaking voice's memory is freed only at the next start while it stays loaded; empty when there is nothing
    /// to say.
    /// </summary>
    public string SilentModeNote
    {
        get
        {
            if (!_silentMode)
            {
                return "";
            }

            var notes = new List<string>();
            if (!_overlay)
            {
                notes.Add(OverlayOffNote);
            }

            if (_voiceHeld)
            {
                notes.Add(VoiceHeldNote);
            }

            return string.Join(" ", notes);
        }
    }

    /// <summary>The Start with Windows switch, as <see cref="CalloutsOn"/> is.</summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (Set(ref _startWithWindows, value, nameof(StartWithWindows)))
            {
                StartWithWindowsRequested?.Invoke(value);
            }
        }
    }

    /// <summary>The Overlay switch, as <see cref="CalloutsOn"/> is, kept in step with the tray's "Overlay".</summary>
    public bool Overlay
    {
        get => _overlay;
        set
        {
            if (Set(ref _overlay, value, nameof(Overlay)))
            {
                Raise(nameof(SilentModeNote));
                OverlayRequested?.Invoke(value);
            }
        }
    }

    /// <summary>The game's folder set as the override, as the app wrote it; null when none is.</summary>
    public string? GameFolder
    {
        get => _gameFolder;
        private set
        {
            if (Set(ref _gameFolder, value, nameof(GameFolder)))
            {
                Raise(nameof(GameFolderText));
                Raise(nameof(HasGameFolder));
            }
        }
    }

    /// <summary>The folder's line: the folder set, or what is used while none is.</summary>
    public string GameFolderText => _gameFolder ?? NoGameFolder;

    /// <summary>Whether a folder is set, so that it can be cleared.</summary>
    public bool HasGameFolder => _gameFolder is not null;

    /// <summary>The private push-to-talk button's name, as the app sent it; null when none is picked.</summary>
    public string? PrivateButton
    {
        get => _privateButton;
        private set => Set(ref _privateButton, value, nameof(PrivateButton));
    }

    /// <summary>The shared push-to-talk button's name, as the app sent it; null when none is picked.</summary>
    public string? SharedButton
    {
        get => _sharedButton;
        private set => Set(ref _sharedButton, value, nameof(SharedButton));
    }

    /// <summary>Why the folder set is not used, or why the one picked was not kept; empty when there is nothing to say.</summary>
    public string GameFolderNote
    {
        get => _gameFolderNote;
        private set => Set(ref _gameFolderNote, value, nameof(GameFolderNote));
    }

    /// <summary>
    /// Shows the settings the app sent, without asking it for a change. A note on a pick not kept stays until the
    /// folder changes, so that a change of another setting does not take it away.
    /// </summary>
    public void Show(AppMessage.SettingsState state)
    {
        Known = true;
        PutCalloutsBack(state.Callouts);
        PutDebriefsBack(state.Debriefs);
        PutRemarksBack(state.Remarks);
        PutStartWithWindowsBack(state.StartWithWindows);
        PutOverlayBack(state.Overlay);
        PutSilentModeBack(state.SilentMode);
        if (_voiceHeld != state.VoiceHeld)
        {
            _voiceHeld = state.VoiceHeld;
            Raise(nameof(SilentModeNote));
        }

        if (state.GameFolder != _gameFolder)
        {
            _pickNote = "";
        }

        GameFolder = state.GameFolder;
        GameFolderNote = state.GameFolderProblem is { } problem ? NotUsed(problem) : _pickNote;
        PrivateButton = state.PrivateButton;
        SharedButton = state.SharedButton;
    }

    /// <summary>Says why the folder the player picked was not kept, as the app answered.</summary>
    public void ShowGameFolderRefused(GameFolderProblem problem) => GameFolderNote = _pickNote = NotKept(problem);

    /// <summary>Says that a folder picked or cleared did not reach the app, so that nothing changed.</summary>
    public void ShowGameFolderNotSent() => GameFolderNote = _pickNote = NotSent;

    /// <summary>Says that the folder dialog failed, so that nothing changed.</summary>
    public void ShowGameFolderPickFailed() => GameFolderNote = _pickNote = PickFailed;

    /// <summary>
    /// Puts the Callouts switch back to <paramref name="on"/> after a flip no app was connected to take, without
    /// asking for a change.
    /// </summary>
    public void PutCalloutsBack(bool on) => Set(ref _calloutsOn, on, nameof(CalloutsOn));

    /// <summary>Puts the Debriefs switch back, as <see cref="PutCalloutsBack"/> does.</summary>
    public void PutDebriefsBack(bool on) => Set(ref _debriefsOn, on, nameof(DebriefsOn));

    /// <summary>Puts the Remarks switch back, as <see cref="PutCalloutsBack"/> does.</summary>
    public void PutRemarksBack(bool on) => Set(ref _remarksOn, on, nameof(RemarksOn));

    /// <summary>Puts the Start with Windows switch back, as <see cref="PutCalloutsBack"/> does.</summary>
    public void PutStartWithWindowsBack(bool on) => Set(ref _startWithWindows, on, nameof(StartWithWindows));

    /// <summary>Puts the Overlay switch back, as <see cref="PutCalloutsBack"/> does.</summary>
    public void PutOverlayBack(bool on)
    {
        if (Set(ref _overlay, on, nameof(Overlay)))
        {
            Raise(nameof(SilentModeNote));
        }
    }

    /// <summary>Puts the Silent Mode switch back, as <see cref="PutCalloutsBack"/> does.</summary>
    public void PutSilentModeBack(bool on)
    {
        if (Set(ref _silentMode, on, nameof(SilentMode)))
        {
            Raise(nameof(SilentModeNote));
        }
    }

    /// <summary>The connection went: the settings wait for the app's state again.</summary>
    public void Forget() => Known = false;

    /// <summary>Why the folder set is not used.</summary>
    public static string NotUsed(GameFolderProblem problem) => problem switch
    {
        GameFolderProblem.NotOnThisPc => "This folder is not used: it is not on a drive of this PC.",
        GameFolderProblem.NoChannelFolder => @"This folder is not used: it is no channel's folder, such as StarCitizen\LIVE.",
        _ => "This folder is not used.",
    };

    /// <summary>Why the folder picked was not kept.</summary>
    public static string NotKept(GameFolderProblem problem) => problem switch
    {
        GameFolderProblem.NotOnThisPc => "The folder picked was not kept: it is not on a drive of this PC.",
        GameFolderProblem.NoChannelFolder => @"The folder picked was not kept: pick a channel's folder, such as StarCitizen\LIVE.",
        _ => "The folder picked was not kept.",
    };

    private bool Set<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
