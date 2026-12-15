namespace Mags.Voice;

/// <summary>Voice is loading, from the app's start until push-to-talk has started or failed.</summary>
public sealed record VoiceLoading;

/// <summary>Voice is loaded and listens for a press.</summary>
public sealed record VoiceReady;

/// <summary>Push-to-talk did not start: no push-to-talk button is picked.</summary>
public sealed record NoButtonPicked;

/// <summary>Push-to-talk did not start: the push-to-talk buttons can't be read.</summary>
public sealed record ButtonsUnreadable;

/// <summary>A picked controller button's device is not connected, so that the button can't be held.</summary>
public sealed record ButtonDeviceMissing;

/// <summary>Windows' privacy settings deny the app the microphone.</summary>
public sealed record MicrophoneDenied;

/// <summary>The microphone can't be opened for another reason.</summary>
public sealed record MicrophoneUnavailable;

/// <summary>The voice chat's mute key was refused by Windows or is not one the app can send, so a private press opens no microphone.</summary>
public sealed record MuteKeyRefused;

/// <summary>The voice chat's mute key is bound to an action in the game, so a private press opens no microphone.</summary>
public sealed record MuteKeyBound;

/// <summary>Push-to-talk did not start: a DLL of the speech-to-text is not beside the executable.</summary>
public sealed record SpeechLibraryMissing;

/// <summary>Push-to-talk did not start: the speech model is not in the app's folder.</summary>
public sealed record SpeechModelMissing;

/// <summary>Push-to-talk did not start: a DLL or the model of the speech-to-text is not the file pinned (DEV-13).</summary>
public sealed record SpeechFileFailedCheck;

/// <summary>Push-to-talk did not start: the speech-to-text's library or model failed to load.</summary>
public sealed record SpeechModelFailed;

/// <summary>
/// Voice's state, which the tray shows beside the app's (docs/voice.md "The App's States"). Each problem is a case of
/// its own, so that a new one is a compile error until it has a text. The text holds no value.
/// </summary>
public union VoiceStatus(
    VoiceLoading,
    VoiceReady,
    NoButtonPicked,
    ButtonsUnreadable,
    ButtonDeviceMissing,
    MicrophoneDenied,
    MicrophoneUnavailable,
    MuteKeyRefused,
    MuteKeyBound,
    SpeechLibraryMissing,
    SpeechModelMissing,
    SpeechFileFailedCheck,
    SpeechModelFailed)
{
    /// <summary>Whether push-to-talk has started and listens for a press, whatever problem a press last had.</summary>
    public bool IsReady => this is not (VoiceLoading or NoButtonPicked or ButtonsUnreadable or SpeechLibraryMissing or SpeechModelMissing or SpeechFileFailedCheck or SpeechModelFailed);

    /// <summary>The tray's second line.</summary>
    public string Text => this switch
    {
        VoiceLoading => "Voice loading",
        VoiceReady => "Voice ready",
        NoButtonPicked => "Voice: no push-to-talk button is picked",
        ButtonsUnreadable => "Voice: the push-to-talk buttons can't be read",
        ButtonDeviceMissing => "Voice: a push-to-talk button's device is missing",
        MicrophoneDenied => "Voice: microphone access is off in Windows' settings",
        MicrophoneUnavailable => "Voice: the microphone is unavailable",
        MuteKeyRefused => "Voice: the chat's mute key can't be sent (Settings, Key Bindings)",
        MuteKeyBound => "Voice: the chat's mute key is bound in the game (Settings, Key Bindings)",
        SpeechLibraryMissing => "Voice: the speech-to-text's DLLs are missing",
        SpeechModelMissing => "Voice: the speech model is not in the app's folder",
        SpeechFileFailedCheck => "Voice: a speech-to-text file failed its check",
        SpeechModelFailed => "Voice: the speech-to-text failed to load",
    };

    /// <summary>
    /// The tooltip's voice line: <see cref="Text"/>, with its notes while voice is ready: answers off without the LLM's
    /// key, since voice works without it, or with the key refused; clips missing; and the microphone picked missing, so
    /// that push-to-talk listens on Windows' default.
    /// </summary>
    /// <param name="keySet">Whether the LLM's key was set when the settings were last read.</param>
    /// <param name="keyRefused">Whether the LLM refused the key at its last request.</param>
    /// <param name="silent">Whether the silent mode is on (docs/voice.md "The Silent Mode").</param>
    public string Line(bool silent, bool keySet, bool keyRefused, bool clipsMissing, bool microphoneMissing)
    {
        var line = Text;
        if (this is not VoiceReady)
        {
            return line;
        }

        if (silent)
        {
            line += ", silent";
        }

        if (!keySet)
        {
            line += ", answers off: no Anthropic key";
        }
        else if (keyRefused)
        {
            line += ", answers off: the Anthropic key was refused";
        }

        if (clipsMissing)
        {
            line += ", clips missing";
        }

        if (microphoneMissing)
        {
            line += ", the microphone picked is missing";
        }

        return line;
    }
}
