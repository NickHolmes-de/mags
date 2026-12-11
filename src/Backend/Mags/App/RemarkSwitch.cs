namespace Mags.App;

/// <summary>
/// Whether Mags may make a remark at a moment for the player's switches (docs/voice-callouts.md "When He Never
/// Speaks"): the Remarks switch on, and no "mute callouts", which holds remarks as it holds the callouts and the
/// debriefs, until "callouts on" or the game's stop.
/// </summary>
internal static class RemarkSwitch
{
    /// <summary>Whether a remark may be made: the remarks switched on and not muted.</summary>
    public static bool Wanted(bool switchedOn, bool muted) => switchedOn && !muted;
}
