using Mags.Voice;

namespace Mags.Tests.Voice;

public sealed class VoiceStatusTests
{
    private static VoiceStatus Of(VoiceStatus status) => status;

    [Fact]
    public void Line_VoiceReadyWithNoProblem_IsItsText() =>
        Assert.Equal("Voice ready", Of(new VoiceReady()).Line(keySet: true, keyRefused: false, microphoneMissing: false));

    [Fact]
    public void Line_VoiceReady_AddsEachNoteInOrder() =>
        Assert.Equal(
            "Voice ready, answers off: no Anthropic key, the microphone picked is missing",
            Of(new VoiceReady()).Line(keySet: false, keyRefused: true, microphoneMissing: true));

    [Fact]
    public void Line_AKeyRefused_SaysSo() =>
        Assert.Equal(
            "Voice ready, answers off: the Anthropic key was refused",
            Of(new VoiceReady()).Line(keySet: true, keyRefused: true, microphoneMissing: false));

    [Fact]
    public void Line_VoiceNotReady_HasNoNotes()
    {
        Assert.Equal("Voice loading", Of(new VoiceLoading()).Line(keySet: false, keyRefused: true, microphoneMissing: true));
        Assert.Equal(
            "Voice: the microphone is unavailable",
            Of(new MicrophoneUnavailable()).Line(keySet: false, keyRefused: false, microphoneMissing: false));
    }

    [Fact]
    public void NoStatus_SaysVoiceIsOff()
    {
        VoiceStatus[] all =
        [
            new VoiceLoading(), new VoiceReady(), new NoButtonPicked(), new ButtonsUnreadable(), new ButtonDeviceMissing(),
            new MicrophoneDenied(), new MicrophoneUnavailable(), new MuteKeyRefused(), new MuteKeyBound(),
            new SpeechLibraryMissing(), new SpeechModelMissing(), new SpeechFileFailedCheck(), new SpeechModelFailed(),
        ];

        Assert.All(all, status => Assert.DoesNotContain("Voice off", status.Text, StringComparison.Ordinal));
    }
}
