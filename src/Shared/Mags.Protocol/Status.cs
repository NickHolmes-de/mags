using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// The game's telemetry service as the Status page shows it (docs/telemetry.md "The Setup Check"),
/// written as its camelCase name.
/// </summary>
[JsonConverter(typeof(TelemetryServiceConverter))]
public enum TelemetryService
{
    /// <summary>No game folder is known, so nothing was checked.</summary>
    NotKnown,

    /// <summary>A line in <c>user.cfg</c> or the variable is missing, and the service has not answered.</summary>
    Off,

    /// <summary>Switched on, and waiting for the game to load in, since the service has not answered in this game run.</summary>
    On,

    /// <summary>The service has answered in this game run.</summary>
    Answering,
}

/// <summary>Writes a <see cref="TelemetryService"/> as its camelCase name, and reads no number.</summary>
internal sealed class TelemetryServiceConverter() : JsonStringEnumConverter<TelemetryService>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>
/// What the game's build offers through its telemetry service (docs/app-ui.md "The Settings Window"), from the actions
/// it listed in this game run and the setup check, never from a build number: a closed hierarchy, so that a number of
/// actions is carried only with commands.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(NotKnown), "notKnown")]
[JsonDerivedType(typeof(CommandsOff), "commandsOff")]
[JsonDerivedType(typeof(ReadingsOnly), "readingsOnly")]
[JsonDerivedType(typeof(ReadingsAndCommands), "readingsAndCommands")]
public closed record BuildOffer
{
    /// <summary>Not known until the service answers in this game run.</summary>
    public sealed record NotKnown : BuildOffer;

    /// <summary>Commands are switched off in <c>user.cfg</c>, since the check finds the actions' line missing.</summary>
    public sealed record CommandsOff : BuildOffer;

    /// <summary>The build takes no actions, with the actions' line in place.</summary>
    public sealed record ReadingsOnly : BuildOffer;

    /// <summary>The build takes <paramref name="Actions"/> actions, and gives readings.</summary>
    public sealed record ReadingsAndCommands(int Actions) : BuildOffer;
}

/// <summary>Why the LLM's answers are off while voice is ready (docs/voice.md "The App's States"), as its camelCase name.</summary>
[JsonConverter(typeof(AnswersOffConverter))]
public enum AnswersOff
{
    /// <summary>No Anthropic key is set.</summary>
    NoKey,

    /// <summary>The LLM refused the key at its last request.</summary>
    KeyRefused,
}

/// <summary>Writes an <see cref="AnswersOff"/> as its camelCase name, and reads no number.</summary>
internal sealed class AnswersOffConverter() : JsonStringEnumConverter<AnswersOff>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>
/// Voice's state, as the tray's second line gives it (docs/voice.md "The App's States"): a closed hierarchy of its
/// cases, which the UI puts into words, so that no text of the tooltip crosses the pipe. Only <see cref="Ready"/>
/// carries the notes, as the tray adds them only then.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Loading), "loading")]
[JsonDerivedType(typeof(Ready), "ready")]
[JsonDerivedType(typeof(NoButtonPicked), "noButtonPicked")]
[JsonDerivedType(typeof(ButtonsUnreadable), "buttonsUnreadable")]
[JsonDerivedType(typeof(ButtonDeviceMissing), "buttonDeviceMissing")]
[JsonDerivedType(typeof(MicrophoneDenied), "microphoneDenied")]
[JsonDerivedType(typeof(MicrophoneUnavailable), "microphoneUnavailable")]
[JsonDerivedType(typeof(MuteKeyRefused), "muteKeyRefused")]
[JsonDerivedType(typeof(MuteKeyBound), "muteKeyBound")]
[JsonDerivedType(typeof(SpeechLibraryMissing), "speechLibraryMissing")]
[JsonDerivedType(typeof(SpeechModelMissing), "speechModelMissing")]
[JsonDerivedType(typeof(SpeechFileFailedCheck), "speechFileFailedCheck")]
[JsonDerivedType(typeof(SpeechModelFailed), "speechModelFailed")]
public closed record VoiceCondition
{
    /// <summary>Voice is loading.</summary>
    public sealed record Loading : VoiceCondition;

    /// <summary>
    /// Voice is loaded and listens for a press, with its notes: why the answers are off, or null when they are on;
    /// clips missing; and the microphone picked missing, so that push-to-talk listens on Windows' default; and the
    /// silent mode on, so that nothing plays.
    /// </summary>
    public sealed record Ready(AnswersOff? AnswersOff, bool ClipsMissing, bool MicrophoneMissing, bool Silent = false) : VoiceCondition;

    /// <summary>No push-to-talk button is picked.</summary>
    public sealed record NoButtonPicked : VoiceCondition;

    /// <summary>The push-to-talk buttons can't be read.</summary>
    public sealed record ButtonsUnreadable : VoiceCondition;

    /// <summary>A picked button's device is missing.</summary>
    public sealed record ButtonDeviceMissing : VoiceCondition;

    /// <summary>Microphone access is off in Windows' settings.</summary>
    public sealed record MicrophoneDenied : VoiceCondition;

    /// <summary>The microphone is unavailable.</summary>
    public sealed record MicrophoneUnavailable : VoiceCondition;

    /// <summary>The chat's mute key can't be sent.</summary>
    public sealed record MuteKeyRefused : VoiceCondition;

    /// <summary>The chat's mute key is bound in the game.</summary>
    public sealed record MuteKeyBound : VoiceCondition;

    /// <summary>The speech-to-text's DLLs are missing.</summary>
    public sealed record SpeechLibraryMissing : VoiceCondition;

    /// <summary>The speech model is not in the app's folder.</summary>
    public sealed record SpeechModelMissing : VoiceCondition;

    /// <summary>A speech-to-text file failed its check.</summary>
    public sealed record SpeechFileFailedCheck : VoiceCondition;

    /// <summary>The speech-to-text failed to load.</summary>
    public sealed record SpeechModelFailed : VoiceCondition;
}
