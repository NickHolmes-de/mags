using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// An action the settings window asks the background app for (ADR 0052), one per action the window offers,
/// written as its camelCase name. A kind whose action is not built yet is never started.
/// </summary>
[JsonConverter(typeof(ActionKindConverter))]
public enum ActionKind
{
    /// <summary>Voice's files downloaded, on the player's consent to the offer shown.</summary>
    Downloads,

    /// <summary>A push-to-talk button picked.</summary>
    PickButton,

    /// <summary>The mute key sent to the voice chat, for the chat to bind.</summary>
    SendMuteKey,

    /// <summary>The mute key held, so that the player hears whether the chat mutes.</summary>
    TestMuteKey,

    /// <summary>The store of places updated, in a child process.</summary>
    UpdateGameData,

    /// <summary>What the game's telemetry service needs added to <c>user.cfg</c> and the user's variable.</summary>
    SwitchOnTelemetry,
}

/// <summary>
/// How an action ended (docs/app-pipe.md "The Actions"): a fixed set, of which each kind ends in only some, so that
/// no text crosses the pipe in an outcome.
/// </summary>
[JsonConverter(typeof(ActionOutcomeConverter))]
public enum ActionOutcome
{
    /// <summary>It did what it was asked.</summary>
    Done,

    /// <summary>The player cancelled it, or the window that needed it went, or the app began to stop.</summary>
    Cancelled,

    /// <summary>It failed, which the app's log says more of, by the failure's type.</summary>
    Failed,

    /// <summary>A download was not the file pinned, or larger than it, so it was deleted.</summary>
    CheckFailed,

    /// <summary>Nothing was pressed in a pick's 10 seconds, so no button was picked.</summary>
    NothingPressed,

    /// <summary>The button pressed in a pick was refused, for the reason its <c>buttonHeard</c> gives.</summary>
    Refused,

    /// <summary>
    /// Windows refused to send the mute key, as it does when the chat runs as administrator and the app does not, or
    /// the key came to be bound in the game.
    /// </summary>
    SendRefused,

    /// <summary>
    /// The store of places' update found no <c>Data.p4k</c> in the game's folder, or took the folder for no channel's,
    /// so nothing was written.
    /// </summary>
    NoGameArchive,

    /// <summary>
    /// Switching telemetry on could not write <c>user.cfg</c> or the user's variable, as when the folder is read-only.
    /// </summary>
    NotWritten,
}

/// <summary>Why an action asked for was not started: a fixed set, as <see cref="ActionOutcome"/> is.</summary>
[JsonConverter(typeof(ActionRefusalConverter))]
public enum ActionRefusal
{
    /// <summary>Another action runs, since one runs at a time.</summary>
    AnotherRuns,

    /// <summary>
    /// The downloads' offer named is not the one the app gave this window, or no longer matches what is missing, so
    /// that the player's consent is always to what was shown.
    /// </summary>
    OfferNotCurrent,

    /// <summary>
    /// A pick of a button was asked for while no window of the connected client's process was in front, so that a pick
    /// never reads a key typed in another window (DATA-26).
    /// </summary>
    WindowNotInFront,

    /// <summary>
    /// The mute key can't be sent or held: it is bound in the game, a push-to-talk button, or not a key the app can
    /// send, as the window's list of keys says.
    /// </summary>
    MuteKeyUnusable,

    /// <summary>
    /// No game folder is found for the store of places' update: the game is not running, no folder is set in General or
    /// the one set was refused, and the default install folder is not there; or the running game's folder is not there.
    /// </summary>
    NoGameFolder,
}

/// <summary>One download of an offer: the file's <paramref name="Name"/>, its size in <paramref name="Bytes"/>, and the <paramref name="Host"/> it comes from.</summary>
public sealed record OfferedDownload(string Name, long Bytes, string Host);

/// <summary>
/// An action's progress: the latest state alone, which the app keeps and sends at most 4 times a second. A closed
/// hierarchy, so that a kind with no share can say a phase instead, once one needs it.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Share), "share")]
public closed record ActionStep
{
    /// <summary>The share done, from 0 to 1.</summary>
    public sealed record Share(double Value) : ActionStep;
}

/// <summary>Writes an <see cref="ActionKind"/> as its camelCase name, and reads no number.</summary>
internal sealed class ActionKindConverter() : JsonStringEnumConverter<ActionKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes an <see cref="ActionOutcome"/> as its camelCase name, and reads no number.</summary>
internal sealed class ActionOutcomeConverter() : JsonStringEnumConverter<ActionOutcome>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes an <see cref="ActionRefusal"/> as its camelCase name, and reads no number.</summary>
internal sealed class ActionRefusalConverter() : JsonStringEnumConverter<ActionRefusal>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
