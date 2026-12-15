namespace Mags.Voice;

/// <summary>
/// A press that came to nothing, of which the player is told (docs/voice-callouts.md "What the Player Is Shown").
/// </summary>
public enum PressDropped
{
    /// <summary>The clip was cut at 15 seconds and dropped.</summary>
    TooLong,

    /// <summary>A private press opened no microphone, since the mute key was refused or is bound in the game.</summary>
    CantMute,
}
