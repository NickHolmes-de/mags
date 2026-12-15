using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Pages;

/// <summary>
/// The app's state in the UI's own words, as the settings window's Status page and the overlay's status panel both say
/// it (docs/app-ui.md "The Settings Window", docs/overlay.md "The Status Panel"), so that the two never say it apart. The game's
/// channel and build come from its folder and <c>Game.log</c>, text the UI did not write, so they are cleaned (GAME-22).
/// </summary>
internal static class StatusWords
{
    /// <summary>What a part says before the app has sent it.</summary>
    public const string NotKnown = "Not known yet";

    /// <summary>The game: not running, or running on its channel with its build once <c>Game.log</c> named it.</summary>
    public static string Game(AppActivity? activity) => activity switch
    {
        null => NotKnown,
        AppActivity.Waiting => "Not running.",
        AppActivity.Recording { Channel: { Length: > 0 } channel, Build: { Length: > 0 } build } => $"Running on {Clean(channel)}, build {Clean(build)}.",
        AppActivity.Recording { Channel: { Length: > 0 } channel } => $"Running on {Clean(channel)}. Its build is known once Game.log names it.",
        AppActivity.Recording { Build: { Length: > 0 } build } => $"Running, build {Clean(build)}.",
        AppActivity.Recording => "Running.",
        AppActivity.LedgerProblem => "Not shown while the ledger can't be written.",
    };

    /// <summary>The telemetry service's state, and that user.cfg can't be read when it can't.</summary>
    public static string Telemetry(AppMessage.TelemetryState? telemetry) => telemetry switch
    {
        null => NotKnown,
        { Service: TelemetryService.Off, Unreadable: true } => GameTelemetryModel.UnreadableWords,
        { Service: TelemetryService.Answering, Unreadable: true } => "Answering, but user.cfg can't be read.",
        _ => telemetry.Service switch
        {
            TelemetryService.NotKnown => "Not known: no game folder is found. Start the game, or set its folder in General.",
            TelemetryService.Off => "Not switched on.",
            TelemetryService.On => "Switched on, and waiting for the game to load in.",
            TelemetryService.Answering => "Answering.",
            _ => NotKnown,
        },
    };

    /// <summary>What the build offers through the service.</summary>
    public static string Offer(AppMessage.TelemetryState? telemetry) => telemetry?.Offer switch
    {
        null => NotKnown,
        BuildOffer.NotKnown => "Not known until the service answers in this game run.",
        BuildOffer.CommandsOff => "Readings only: commands are switched off in user.cfg.",
        BuildOffer.ReadingsOnly => "Readings only: this build takes no commands.",
        BuildOffer.ReadingsAndCommands { Actions: var actions } => $"Readings and commands ({actions} actions).",
    };

    /// <summary>Voice's state, as the tray's second line gives it.</summary>
    public static string Voice(AppMessage.VoiceState? voice) => voice?.Condition switch
    {
        null => NotKnown,
        VoiceCondition.Loading => "Loading.",
        VoiceCondition.Ready ready => Ready(ready),
        VoiceCondition.NoButtonPicked => "No push-to-talk button is picked.",
        VoiceCondition.ButtonsUnreadable => "The push-to-talk buttons can't be read.",
        VoiceCondition.ButtonDeviceMissing => "A push-to-talk button's device is missing.",
        VoiceCondition.MicrophoneDenied => "Microphone access is off in Windows' settings.",
        VoiceCondition.MicrophoneUnavailable => "The microphone is unavailable.",
        VoiceCondition.MuteKeyRefused => "The chat's mute key can't be sent.",
        VoiceCondition.MuteKeyBound => "The chat's mute key is bound in the game.",
        VoiceCondition.SpeechLibraryMissing => "The speech-to-text's DLLs are missing.",
        VoiceCondition.SpeechModelMissing => "The speech model is not in the app's folder.",
        VoiceCondition.SpeechFileFailedCheck => "A speech-to-text file failed its check.",
        VoiceCondition.SpeechModelFailed => "The speech-to-text failed to load.",
    };

    /// <summary>The ledger: recording, or why it can't be written.</summary>
    public static string Ledger(AppActivity? activity) => activity switch
    {
        null => NotKnown,
        AppActivity.LedgerProblem => "It can't be written. The app's log says why.",
        AppActivity.Recording => "Recording.",
        AppActivity.Waiting => "Waiting for the game.",
    };

    /// <summary>Voice ready, with its notes, each after a comma, as the tray gives them.</summary>
    private static string Ready(VoiceCondition.Ready ready)
    {
        var notes = new List<string>();
        if (ready.Silent)
        {
            notes.Add("silent");
        }

        switch (ready.AnswersOff)
        {
            case AnswersOff.NoKey:
                notes.Add("answers off: no Anthropic key");
                break;
            case AnswersOff.KeyRefused:
                notes.Add("answers off: the Anthropic key was refused");
                break;
        }

        if (ready.ClipsMissing)
        {
            notes.Add("clips missing");
        }

        if (ready.MicrophoneMissing)
        {
            notes.Add("the microphone picked is missing, so push-to-talk listens on Windows' default");
        }

        return notes.Count == 0 ? "Ready." : $"Ready, {string.Join(", ", notes)}.";
    }

    private static string Clean(string text) => UnsafeCharacters.Replace(text);
}
