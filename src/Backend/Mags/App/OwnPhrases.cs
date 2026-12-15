using Mags.Logging;
using Mags.Voice.Phrases;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// The app's own phrases (docs/voice-callouts.md "The App's Own Phrases"), on the dispatcher: "mute callouts" silences
/// the callouts, and with them the debriefs and Mags's remarks (<see cref="RemarkSwitch"/>), until "callouts on" or the game's stop, held in memory only, and each shows its line; "debrief" and
/// "debrief session" ask <see cref="DebriefTriggers"/> for one.
/// </summary>
/// <param name="say">Queues what the player hears: the speaker's queue.</param>
/// <param name="requested">Asks for a debrief, of the session when true: <see cref="DebriefTriggers.Requested"/>.</param>
internal sealed class OwnPhrases(Callouts callouts, Action<Saying> say, Action<bool> requested, AppLog log)
{
    /// <summary>
    /// Carries out one of the app's own phrases. Each kind is named, so that a new one is noticed here: the
    /// confirmation's two are <c>CommandRunner</c>'s and never reach it, and one the enum doesn't name throws rather
    /// than do nothing.
    /// </summary>
    public void Said(WholePhraseKind kind)
    {
        Action carryOut = kind switch
        {
            WholePhraseKind.MuteCallouts => () =>
            {
                callouts.Muted = true;
                log.Info("The callouts were muted");
                say(new LineSaying(FixedLines.CalloutsMuted));
            },
            WholePhraseKind.CalloutsOn => () =>
            {
                callouts.Muted = false;
                log.Info("The callouts' mute ended");
                say(new LineSaying(FixedLines.CalloutsOn));
            },
            WholePhraseKind.Debrief => () => requested(false),
            WholePhraseKind.DebriefSession => () => requested(true),
            WholePhraseKind.Confirm or WholePhraseKind.Cancel => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The confirmation's phrases are the command runner's"),

            // Only a value cast from a number no member has reaches here (CS8524).
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not one of the app's own phrases"),
        };
        carryOut();
    }
}
