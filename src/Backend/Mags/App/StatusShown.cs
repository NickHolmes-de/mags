using Mags.Game.Telemetry.Setup;
using Mags.Protocol;
using Mags.Voice;
using TelemetryCheck = Mags.Game.Telemetry.Setup.SetupCheck;

namespace Mags.App;

/// <summary>
/// The states the settings window's Status page shows (docs/app-ui.md "The Settings Window"), worked out from the app's
/// own as typed messages, so that no text of the tooltip crosses the pipe.
/// </summary>
internal static class StatusShown
{
    /// <summary>
    /// The telemetry service's state, and what the build offers: commands off while the check finds the actions' line
    /// missing, whatever the build; else not known until the service has listed its actions in this game run; else
    /// readings only for none, or readings and commands with their number. A <c>user.cfg</c> that can't be read is
    /// unreadable, never missing, so that no "Switch on" is offered that would fail reading the same file.
    /// </summary>
    /// <param name="status">The service's state, as the setup check and the stream find it.</param>
    /// <param name="check">The setup check's last result; null while no folder is known.</param>
    /// <param name="actions">How many actions the service listed in this game run; null until it has.</param>
    /// <param name="saysRestart">Whether the restart's words are said (<see cref="TelemetrySetup.SaysRestart"/>).</param>
    public static AppMessage.TelemetryState Telemetry(TelemetryStatus status, TelemetryCheck? check, int? actions, bool saysRestart)
    {
        var service = status switch
        {
            TelemetryStatus.Off => TelemetryService.Off,
            TelemetryStatus.On => TelemetryService.On,
            TelemetryStatus.Answering => TelemetryService.Answering,
            _ => TelemetryService.NotKnown,
        };
        BuildOffer offer = (check, actions) switch
        {
            ({ Error: null, ActionsLineMissing: true }, _) => new BuildOffer.CommandsOff(),
            (_, null) => new BuildOffer.NotKnown(),
            (_, 0) => new BuildOffer.ReadingsOnly(),
            (_, { } count) => new BuildOffer.ReadingsAndCommands(count),
        };
        return new AppMessage.TelemetryState(
            service,
            offer,
            Missing: check is { Error: null, IsOn: false },
            Unreadable: check is { Error: not null },
            saysRestart);
    }

    /// <summary>
    /// Voice's state, as the tray's second line gives it (<see cref="VoiceStatus.Line"/>): a case for each of
    /// <see cref="VoiceStatus"/>'s, with the notes while it is ready. A switch over the union, so that a case added to
    /// it fails the build here until it has one of the protocol's.
    /// </summary>
    /// <param name="keySet">Whether the LLM's key was set when the settings were last read.</param>
    /// <param name="keyRefused">Whether the LLM refused the key at its last request.</param>
    /// <param name="offersTryAgain">Whether the tray offers "Try voice again".</param>
    /// <param name="silent">Whether the silent mode is on.</param>
    public static AppMessage.VoiceState Voice(VoiceStatus status, bool silent, bool keySet, bool keyRefused, bool clipsMissing, bool microphoneMissing, bool offersTryAgain)
    {
        VoiceCondition condition = status switch
        {
            VoiceLoading => new VoiceCondition.Loading(),
            VoiceReady => new VoiceCondition.Ready(!keySet ? AnswersOff.NoKey : keyRefused ? AnswersOff.KeyRefused : null, clipsMissing, microphoneMissing, silent),
            NoButtonPicked => new VoiceCondition.NoButtonPicked(),
            ButtonsUnreadable => new VoiceCondition.ButtonsUnreadable(),
            ButtonDeviceMissing => new VoiceCondition.ButtonDeviceMissing(),
            MicrophoneDenied => new VoiceCondition.MicrophoneDenied(),
            MicrophoneUnavailable => new VoiceCondition.MicrophoneUnavailable(),
            MuteKeyRefused => new VoiceCondition.MuteKeyRefused(),
            MuteKeyBound => new VoiceCondition.MuteKeyBound(),
            SpeechLibraryMissing => new VoiceCondition.SpeechLibraryMissing(),
            SpeechModelMissing => new VoiceCondition.SpeechModelMissing(),
            SpeechFileFailedCheck => new VoiceCondition.SpeechFileFailedCheck(),
            SpeechModelFailed => new VoiceCondition.SpeechModelFailed(),
        };
        return new AppMessage.VoiceState(condition, offersTryAgain);
    }
}
