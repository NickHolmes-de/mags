using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Keys;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;
using Mags.Voice.Llm;
using Mags.Voice.Recognition;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// The devices voice reads and sends to, the speech-to-text, the voice that speaks and the downloads' network, so that
/// a test stands in for Raw Input, the microphone, <c>SendInput</c>, <c>whisper.cpp</c>, the playback, the voice and
/// the hosts (docs/voice.md "Where the Code Lives").
/// </summary>
/// <param name="Reader">Reads the picked push-to-talk buttons while push-to-talk runs.</param>
/// <param name="Picker">Picks a push-to-talk button for the settings window, and names a button picked.</param>
/// <param name="Keyboard">Sends the chat's mute key and the commands' presses, and says whether the game has the focus.</param>
/// <param name="Speech">Checks and loads the speech-to-text as push-to-talk starts.</param>
/// <param name="Sound">Plays a Windows system sound, standing in for a clip that is missing.</param>
/// <param name="Keys">The cloud services' API keys, in Windows' Credential Manager.</param>
/// <param name="Output">The default playback device.</param>
/// <param name="Voice">The voice that says dynamic text: <see cref="SilentVoice"/> while the app has none.</param>
/// <param name="Llm">Anthropic's Messages API.</param>
/// <param name="Downloads">The network the Voice Files page's downloads go through; null for the real one.</param>
/// <param name="InFront">
/// Whether a window of the process given is the foreground window, which a pick of a button needs (DATA-26); null for
/// Windows' own.
/// </param>
/// <param name="Wait">Waits a time, as the mute key's send and test do; null for the clock's own.</param>
/// <param name="Devices">Lists the connected playback devices, for the Audio page; null for Windows' own.</param>
/// <param name="Microphones">Lists the connected microphones, for the Audio page; null for Windows' own.</param>
internal sealed record VoiceParts(
    IButtonReader Reader,
    IButtonPicker Picker,
    IMicrophone Microphone,
    IGameKeyboard Keyboard,
    ISpeechLoader Speech,
    Action<SystemSound> Sound,
    IKeyStore Keys,
    IAudioOutput Output,
    ISpeechSynthesis Voice,
    ILlmClient Llm,
    HttpMessageHandler? Downloads = null,
    Func<int, bool>? InFront = null,
    Func<TimeSpan, CancellationToken, Task>? Wait = null,
    Func<IReadOnlyList<AudioDevice>?>? Devices = null,
    Func<IReadOnlyList<AudioDevice>?>? Microphones = null);

/// <summary>The Windows system sounds that stand in for a missing clip: <c>MessageBeep</c>'s.</summary>
internal enum SystemSound : uint
{
    /// <summary><c>MB_ICONQUESTION</c>, for a destructive command's question.</summary>
    Question = 0x20,

    /// <summary><c>MB_ICONEXCLAMATION</c>, for a command not sent or not understood.</summary>
    Warning = 0x30,
}

internal static class SystemSounds
{
    /// <summary>The system sound that stands in for the clip of a name: the question's for a question, else the warning's.</summary>
    public static SystemSound StandIn(string clip) => ClipTable.IsQuestion(clip) ? SystemSound.Question : SystemSound.Warning;
}

/// <summary>
/// The chat's mute key for <see cref="Voice.PushToTalk"/> and Key Bindings' send and test: a
/// <see cref="ChatMute"/> on the key the settings name, replaced each time voice loads, since the settings are read
/// again then. Each hold is counted, so that the key goes up only once every hold is let go, and a test that ends
/// during a private press never unmutes the chat while the player speaks.
/// </summary>
internal sealed class SettingsChatMute(IGameKeyboard keyboard, Func<ActionBindings> bindings) : IChatMute
{
    private readonly Lock _gate = new();
    private ChatMute? _mute;
    private string? _key;

    // The mute whose key is down, so that the key a press put down is the one let up, whatever key is used meanwhile,
    // and how many holds keep it down.
    private ChatMute? _down;
    private int _holds;

    /// <summary>
    /// Uses <paramref name="key"/>, the game's name of the mute key, from the next press on; the same key again changes
    /// nothing.
    /// </summary>
    public void Use(string key)
    {
        lock (_gate)
        {
            if (_mute is null || !string.Equals(_key, key, StringComparison.Ordinal))
            {
                _mute = new ChatMute(keyboard, bindings, key);
                _key = key;
            }
        }
    }

    /// <summary>
    /// Puts the mute key down, or counts one more hold of the key already down; refused when no key is in use yet.
    /// </summary>
    public ChatMuteOutcome Down()
    {
        lock (_gate)
        {
            if (_down is not null)
            {
                _holds++;
                return ChatMuteOutcome.Sent;
            }

            if (_mute is not { } mute)
            {
                return ChatMuteOutcome.Refused;
            }

            var outcome = mute.Down();
            if (outcome == ChatMuteOutcome.Sent)
            {
                _down = mute;
                _holds = 1;
            }

            return outcome;
        }
    }

    /// <summary>
    /// Lets one hold go: the key that went down goes up once no hold is left, even when another key has been taken into
    /// use since.
    /// </summary>
    public void Up()
    {
        lock (_gate)
        {
            if (_holds > 1)
            {
                _holds--;
                return;
            }

            _holds = 0;
            var mute = _down ?? _mute;
            _down = null;
            mute?.Up();
        }
    }
}
