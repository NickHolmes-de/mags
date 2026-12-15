using Mags.App;
using Mags.Game;
using Mags.Game.Telemetry.Setup;
using Mags.Protocol;
using Mags.Voice;
using TelemetryCheck = Mags.Game.Telemetry.Setup.SetupCheck;

namespace Mags.Tests.App;

public sealed class StatusShownTests
{
    private static readonly GameInstall Install = new(@"C:\Games\StarCitizen\LIVE", "LIVE");

    private static readonly TelemetryCheck AllOn = new(Install, [], VariableMissing: false, Error: null);

    public static TheoryData<TelemetryStatus, TelemetryService> Services() => new()
    {
        { TelemetryStatus.Unknown, TelemetryService.NotKnown },
        { TelemetryStatus.Off, TelemetryService.Off },
        { TelemetryStatus.On, TelemetryService.On },
        { TelemetryStatus.Answering, TelemetryService.Answering },
    };

    [Theory]
    [MemberData(nameof(Services))]
    public void Telemetry_EachStatus_IsTheProtocolsService(TelemetryStatus status, TelemetryService service)
    {
        Assert.Equal(service, StatusShown.Telemetry(status, AllOn, actions: null, saysRestart: false).Service);
    }

    [Fact]
    public void Telemetry_ActionsLineMissing_CommandsOffWhateverTheBuildListed()
    {
        var check = AllOn with { Missing = [TelemetrySetup.ActionsLine] };

        Assert.Equal(new BuildOffer.CommandsOff(), StatusShown.Telemetry(TelemetryStatus.Answering, check, actions: 112, saysRestart: false).Offer);
    }

    [Fact]
    public void Telemetry_ActionsNotListedYet_OfferNotKnown()
    {
        Assert.Equal(new BuildOffer.NotKnown(), StatusShown.Telemetry(TelemetryStatus.On, AllOn, actions: null, saysRestart: false).Offer);
    }

    [Fact]
    public void Telemetry_NoActionsListed_ReadingsOnly()
    {
        Assert.Equal(new BuildOffer.ReadingsOnly(), StatusShown.Telemetry(TelemetryStatus.Answering, AllOn, actions: 0, saysRestart: false).Offer);
    }

    [Fact]
    public void Telemetry_ActionsListed_ReadingsAndCommandsWithTheirNumber()
    {
        Assert.Equal(new BuildOffer.ReadingsAndCommands(112), StatusShown.Telemetry(TelemetryStatus.Answering, AllOn, actions: 112, saysRestart: false).Offer);
    }

    [Fact]
    public void Telemetry_NoFolderKnown_OfferFromTheActionsAlone()
    {
        Assert.Equal(new BuildOffer.NotKnown(), StatusShown.Telemetry(TelemetryStatus.Unknown, check: null, actions: null, saysRestart: false).Offer);
    }

    [Fact]
    public void Telemetry_UserCfgUnreadable_NotTakenForCommandsOff()
    {
        var check = AllOn with { Missing = [], Error = "user.cfg can't be read" };

        Assert.Equal(new BuildOffer.ReadingsOnly(), StatusShown.Telemetry(TelemetryStatus.Answering, check, actions: 0, saysRestart: false).Offer);
    }

    [Fact]
    public void Telemetry_ALineMissing_IsMissing()
    {
        var check = AllOn with { Missing = [TelemetrySetup.ActionsLine] };

        Assert.True(StatusShown.Telemetry(TelemetryStatus.Off, check, actions: null, saysRestart: false).Missing);
    }

    [Fact]
    public void Telemetry_ALineMissing_NotUnreadable()
    {
        var check = AllOn with { Missing = [TelemetrySetup.ActionsLine] };

        Assert.False(StatusShown.Telemetry(TelemetryStatus.Off, check, actions: null, saysRestart: false).Unreadable);
    }

    [Fact]
    public void Telemetry_UserCfgUnreadable_UnreadableAndNotMissing()
    {
        var check = AllOn with { Error = "user.cfg can't be read" };

        var state = StatusShown.Telemetry(TelemetryStatus.Off, check, actions: null, saysRestart: false);

        Assert.True(state.Unreadable);
        Assert.False(state.Missing);
    }

    [Fact]
    public void Telemetry_AllInPlaceOrNoFolder_NeitherMissingNorUnreadable()
    {
        var on = StatusShown.Telemetry(TelemetryStatus.On, AllOn, actions: null, saysRestart: false);
        var noFolder = StatusShown.Telemetry(TelemetryStatus.Unknown, check: null, actions: null, saysRestart: false);

        Assert.False(on.Missing || on.Unreadable);
        Assert.False(noFolder.Missing || noFolder.Unreadable);
    }

    [Fact]
    public void Telemetry_SaysRestart_PassedOn()
    {
        Assert.True(StatusShown.Telemetry(TelemetryStatus.On, AllOn, actions: null, saysRestart: true).SaysRestart);
    }

    public static TheoryData<VoiceStatus, VoiceCondition> Conditions() => new()
    {
        { new VoiceStatus(new VoiceLoading()), new VoiceCondition.Loading() },
        { new VoiceStatus(new NoButtonPicked()), new VoiceCondition.NoButtonPicked() },
        { new VoiceStatus(new ButtonsUnreadable()), new VoiceCondition.ButtonsUnreadable() },
        { new VoiceStatus(new ButtonDeviceMissing()), new VoiceCondition.ButtonDeviceMissing() },
        { new VoiceStatus(new MicrophoneDenied()), new VoiceCondition.MicrophoneDenied() },
        { new VoiceStatus(new MicrophoneUnavailable()), new VoiceCondition.MicrophoneUnavailable() },
        { new VoiceStatus(new MuteKeyRefused()), new VoiceCondition.MuteKeyRefused() },
        { new VoiceStatus(new MuteKeyBound()), new VoiceCondition.MuteKeyBound() },
        { new VoiceStatus(new SpeechLibraryMissing()), new VoiceCondition.SpeechLibraryMissing() },
        { new VoiceStatus(new SpeechModelMissing()), new VoiceCondition.SpeechModelMissing() },
        { new VoiceStatus(new SpeechFileFailedCheck()), new VoiceCondition.SpeechFileFailedCheck() },
        { new VoiceStatus(new SpeechModelFailed()), new VoiceCondition.SpeechModelFailed() },
    };

    [Theory]
    [MemberData(nameof(Conditions))]
    public void Voice_EachProblem_IsItsOwnCaseWithNoNotes(VoiceStatus status, VoiceCondition condition)
    {
        var state = StatusShown.Voice(status, silent: true, keySet: false, keyRefused: true, clipsMissing: true, microphoneMissing: true, offersTryAgain: true);

        Assert.Equal(new AppMessage.VoiceState(condition, OffersTryAgain: true), state);
    }

    [Theory]
    [InlineData(false, false, AnswersOff.NoKey)]
    [InlineData(false, true, AnswersOff.NoKey)]
    [InlineData(true, true, AnswersOff.KeyRefused)]
    [InlineData(true, false, null)]
    public void Voice_Ready_CarriesWhyTheAnswersAreOff(bool keySet, bool keyRefused, AnswersOff? answersOff)
    {
        var state = StatusShown.Voice(new VoiceStatus(new VoiceReady()), silent: true, keySet, keyRefused, clipsMissing: true, microphoneMissing: true, offersTryAgain: false);

        Assert.Equal(new VoiceCondition.Ready(answersOff, ClipsMissing: true, MicrophoneMissing: true, Silent: true), state.Condition);
        Assert.False(state.OffersTryAgain);
    }
}
