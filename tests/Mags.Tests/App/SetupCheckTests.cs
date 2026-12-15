using Mags.App;
using Mags.Tests.Voice;
using Mags.Voice.Buttons;
using Mags.Voice.Recognition;

namespace Mags.Tests.App;

public sealed class SetupCheckTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly FakeKeyStore _keys = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void State_NothingInPlace_IsNothingDone()
    {
        var state = new SetupCheck(_folder, _keys).State(new Settings(), placesDone: false, telemetryDone: false);

        Assert.False(state.Seen);
        Assert.False(state.GameTelemetry);
        Assert.False(state.VoiceFiles);
        Assert.False(state.PushToTalk);
        Assert.False(state.AnthropicKey);
        Assert.False(state.GameData);
        Assert.False(state.Overlay);
    }

    [Fact]
    public void State_EverySettingInPlace_IsEachDoneButTheOverlay()
    {
        File.WriteAllText(Path.Combine(_folder, SpeechFiles.Model.Name), "");

        _keys.Keys["anthropic"] = "sk-ant-api03-MARKERkey000000000000";
        var settings = new Settings { SetupSeen = true, SharedButton = PushToTalkButton.Key(0x1D, extended: true) };

        var state = new SetupCheck(_folder, _keys).State(settings, placesDone: true, telemetryDone: true);

        Assert.True(state.Seen);
        Assert.True(state.GameTelemetry);
        Assert.True(state.VoiceFiles);
        Assert.True(state.PushToTalk);
        Assert.True(state.AnthropicKey);
        Assert.True(state.GameData);
        Assert.False(state.Overlay);
    }
}
