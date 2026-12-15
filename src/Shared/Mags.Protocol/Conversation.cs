using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// The voice panel's passing stage (docs/overlay.md "The Voice Panel"): a closed hierarchy, so that the mode and the
/// chat's state are carried only while listening.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Listening), "listening")]
[JsonDerivedType(typeof(WaitingForAnswer), "waiting")]
[JsonDerivedType(typeof(Speaking), "speaking")]
[JsonDerivedType(typeof(Idle), "idle")]
public closed record VoicePanelStage
{
    /// <summary>A push-to-talk button is held, in <paramref name="Mode"/>, with what the chat hears.</summary>
    public sealed record Listening(ButtonMode Mode, ChatMuted ChatMuted) : VoicePanelStage;

    /// <summary>
    /// The utterance was handed to the LLM, and neither its first sentence nor its end has come; <c>waiting</c> in the
    /// JSON, named apart from <see cref="AppActivity.Waiting"/> so that the generated JSON tells the two apart.
    /// </summary>
    public sealed record WaitingForAnswer : VoicePanelStage;

    /// <summary>The speaker shows what it started, with no button held and no answer waited on.</summary>
    public sealed record Speaking : VoicePanelStage;

    /// <summary>None of these: nothing is held, waited on or spoken.</summary>
    public sealed record Idle : VoicePanelStage;
}

/// <summary>What the voice chat hears while a push-to-talk button is held, written as its camelCase name.</summary>
[JsonConverter(typeof(ChatMutedConverter))]
public enum ChatMuted
{
    /// <summary>A private press, with the mute key down.</summary>
    Muted,

    /// <summary>A shared press: the chat hears the player.</summary>
    Open,

    /// <summary>A private press whose mute key was refused, so that no microphone opened and the chat was not muted.</summary>
    NotMuted,
}

/// <summary>What a line of the conversation is (docs/overlay.md "The Voice Panel"), written as its camelCase name.</summary>
[JsonConverter(typeof(ConversationKindConverter))]
public enum ConversationKind
{
    /// <summary>The text recognised from a press, with the model's noise markers taken out.</summary>
    Heard,

    /// <summary>A typed question.</summary>
    Typed,

    /// <summary>A command sent to the game, by its phrase.</summary>
    Sent,

    /// <summary>A sentence of an answer, as it is shown.</summary>
    Answer,

    /// <summary>A fixed line's words, as it is shown.</summary>
    Fixed,

    /// <summary>A callout's words, as it is shown.</summary>
    Callout,

    /// <summary>A sentence of a debrief, as it is shown.</summary>
    Debrief,
}

/// <summary>Writes a <see cref="ChatMuted"/> as its camelCase name, and reads no number.</summary>
internal sealed class ChatMutedConverter() : JsonStringEnumConverter<ChatMuted>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="ConversationKind"/> as its camelCase name, and reads no number.</summary>
internal sealed class ConversationKindConverter() : JsonStringEnumConverter<ConversationKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
