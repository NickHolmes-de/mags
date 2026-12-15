using Mags.Protocol;
using MagsUI;
using MagsUI.Link;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class StatusPageModelTests
{
    private readonly List<SettingsPage> _opened = [];
    private readonly StatusPageModel _model;

    public StatusPageModelTests() => _model = new StatusPageModel(new GameTelemetryModel(new ActionModel(), _opened.Add), _opened.Add);

    [Fact]
    public void Parts_NothingSent_AreNotKnownYet()
    {
        Assert.All(
            [_model.GameText, _model.TelemetryText, _model.OfferText, _model.VoiceText, _model.LedgerText, _model.SetupText],
            text => Assert.Equal(StatusPageModel.NotKnown, text));
        Assert.False(_model.OffersTryAgain);
    }

    [Fact]
    public void LinkText_IsTheLinksSentence()
    {
        _model.ShowLink(new LinkState(new NotRunning()));

        Assert.Equal(new LinkState(new NotRunning()).Text, _model.LinkText);
    }

    public static TheoryData<AppActivity, string, string> Activities() => new()
    {
        { new AppActivity.Waiting(), "Not running.", "Waiting for the game." },
        { new AppActivity.Recording("PTU", "4.10.1.98765"), "Running on PTU, build 4.10.1.98765.", "Recording." },
        { new AppActivity.Recording("LIVE", null), "Running on LIVE. Its build is known once Game.log names it.", "Recording." },
        { new AppActivity.Recording(null, "4.10.1.98765"), "Running, build 4.10.1.98765.", "Recording." },
        { new AppActivity.Recording(null, null), "Running.", "Recording." },
        { new AppActivity.Recording("", ""), "Running.", "Recording." },
        { new AppActivity.Recording($"P{(char)0x1B}TU", null), "Running on P?TU. Its build is known once Game.log names it.", "Recording." },
        { new AppActivity.LedgerProblem(), "Not shown while the ledger can't be written.", "It can't be written. The app's log says why." },
    };

    [Theory]
    [MemberData(nameof(Activities))]
    public void ShowActivity_SaysTheGameAndTheLedger(AppActivity activity, string game, string ledger)
    {
        _model.ShowActivity(activity);

        Assert.Equal((game, ledger), (_model.GameText, _model.LedgerText));
    }

    public static TheoryData<TelemetryService, string> Services() => new()
    {
        { TelemetryService.NotKnown, "Not known: no game folder is found. Start the game, or set its folder in General." },
        { TelemetryService.Off, "Not switched on." },
        { TelemetryService.On, "Switched on, and waiting for the game to load in." },
        { TelemetryService.Answering, "Answering." },
    };

    [Theory]
    [MemberData(nameof(Services))]
    public void ShowTelemetry_SaysTheService(TelemetryService service, string text)
    {
        _model.ShowTelemetry(new AppMessage.TelemetryState(service, new BuildOffer.NotKnown(), Missing: false, Unreadable: false, SaysRestart: false));

        Assert.Equal(text, _model.TelemetryText);
    }

    [Fact]
    public void ShowTelemetry_OffAndUnreadable_SaysUserCfgCantBeRead()
    {
        _model.ShowTelemetry(new AppMessage.TelemetryState(TelemetryService.Off, new BuildOffer.NotKnown(), Missing: false, Unreadable: true, SaysRestart: false));

        Assert.Equal(GameTelemetryModel.UnreadableWords, _model.TelemetryText);
    }

    [Fact]
    public void ShowTelemetry_AnsweringAndUnreadable_SaysBoth()
    {
        _model.ShowTelemetry(new AppMessage.TelemetryState(TelemetryService.Answering, new BuildOffer.NotKnown(), Missing: false, Unreadable: true, SaysRestart: false));

        Assert.Equal("Answering, but user.cfg can't be read.", _model.TelemetryText);
    }

    public static TheoryData<BuildOffer, string> Offers() => new()
    {
        { new BuildOffer.NotKnown(), "Not known until the service answers in this game run." },
        { new BuildOffer.CommandsOff(), "Readings only: commands are switched off in user.cfg." },
        { new BuildOffer.ReadingsOnly(), "Readings only: this build takes no commands." },
        { new BuildOffer.ReadingsAndCommands(112), "Readings and commands (112 actions)." },
    };

    [Theory]
    [MemberData(nameof(Offers))]
    public void ShowTelemetry_SaysWhatTheBuildOffers(BuildOffer offer, string text)
    {
        _model.ShowTelemetry(new AppMessage.TelemetryState(TelemetryService.Answering, offer, Missing: false, Unreadable: false, SaysRestart: false));

        Assert.Equal(text, _model.OfferText);
    }

    public static TheoryData<VoiceCondition, string> Conditions() => new()
    {
        { new VoiceCondition.Loading(), "Loading." },
        { new VoiceCondition.Ready(null, ClipsMissing: false, MicrophoneMissing: false), "Ready." },
        { new VoiceCondition.Ready(AnswersOff.NoKey, ClipsMissing: true, MicrophoneMissing: false), "Ready, answers off: no Anthropic key, clips missing." },
        { new VoiceCondition.Ready(AnswersOff.KeyRefused, ClipsMissing: false, MicrophoneMissing: false), "Ready, answers off: the Anthropic key was refused." },
        { new VoiceCondition.Ready(null, ClipsMissing: false, MicrophoneMissing: true), "Ready, the microphone picked is missing, so push-to-talk listens on Windows' default." },
        { new VoiceCondition.Ready(AnswersOff.NoKey, ClipsMissing: true, MicrophoneMissing: false, Silent: true), "Ready, silent, answers off: no Anthropic key, clips missing." },
        { new VoiceCondition.NoButtonPicked(), "No push-to-talk button is picked." },
        { new VoiceCondition.ButtonsUnreadable(), "The push-to-talk buttons can't be read." },
        { new VoiceCondition.ButtonDeviceMissing(), "A push-to-talk button's device is missing." },
        { new VoiceCondition.MicrophoneDenied(), "Microphone access is off in Windows' settings." },
        { new VoiceCondition.MicrophoneUnavailable(), "The microphone is unavailable." },
        { new VoiceCondition.MuteKeyRefused(), "The chat's mute key can't be sent." },
        { new VoiceCondition.MuteKeyBound(), "The chat's mute key is bound in the game." },
        { new VoiceCondition.SpeechLibraryMissing(), "The speech-to-text's DLLs are missing." },
        { new VoiceCondition.SpeechModelMissing(), "The speech model is not in the app's folder." },
        { new VoiceCondition.SpeechFileFailedCheck(), "A speech-to-text file failed its check." },
        { new VoiceCondition.SpeechModelFailed(), "The speech-to-text failed to load." },
    };

    [Theory]
    [MemberData(nameof(Conditions))]
    public void ShowVoice_PutsEachCaseIntoWords(VoiceCondition condition, string text)
    {
        _model.ShowVoice(new AppMessage.VoiceState(condition, OffersTryAgain: false));

        Assert.Equal(text, _model.VoiceText);
    }

    [Fact]
    public void TryVoiceAgain_Offered_AsksTheApp()
    {
        var asked = 0;
        _model.TryVoiceAgainRequested += () => asked++;
        _model.ShowVoice(new AppMessage.VoiceState(new VoiceCondition.SpeechModelMissing(), OffersTryAgain: true));

        _model.TryVoiceAgain.Execute(null);

        Assert.True(_model.OffersTryAgain);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void TryVoiceAgain_NotOffered_AsksNothing()
    {
        var asked = 0;
        _model.TryVoiceAgainRequested += () => asked++;
        _model.ShowVoice(new AppMessage.VoiceState(new VoiceCondition.Loading(), OffersTryAgain: false));

        _model.TryVoiceAgain.Execute(null);

        Assert.Equal(0, asked);
    }

    [Theory]
    [InlineData(true, true, "Every step is done.")]
    [InlineData(false, true, "1 step is not done.")]
    [InlineData(false, false, "2 steps are not done.")]
    public void ShowSetup_SaysHowManyStepsAreLeft(bool voiceFiles, bool gameData, string text)
    {
        _model.ShowSetup(new AppMessage.SetupState(Seen: true, GameTelemetry: true, voiceFiles, PushToTalk: true, Speaking: true, AnthropicKey: true, gameData, Overlay: false));

        Assert.Equal(text, _model.SetupText);
    }

    [Fact]
    public void OpenSetup_OpensSettingUp()
    {
        _model.OpenSetup.Execute(null);

        Assert.Equal([SettingsPage.SettingUp], _opened);
    }

    [Fact]
    public void Show_NullAfterAState_IsNotKnownAgain()
    {
        _model.ShowActivity(new AppActivity.Waiting());
        _model.ShowVoice(new AppMessage.VoiceState(new VoiceCondition.Loading(), OffersTryAgain: true));

        _model.ShowActivity(null);
        _model.ShowVoice(null);

        Assert.Equal((StatusPageModel.NotKnown, StatusPageModel.NotKnown, false), (_model.GameText, _model.VoiceText, _model.OffersTryAgain));
    }
}
