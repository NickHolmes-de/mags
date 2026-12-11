using Mags.Logging;
using Mags.Voice;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;

namespace Mags.Tests.Voice;

public sealed class RecogniserTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeSpeechLoader _loader = new();
    private readonly TimerTime _time = new();
    private readonly List<Utterance> _heard = [];
    private readonly List<string> _shown = [];
    private readonly Recogniser _recogniser;

    public RecogniserTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _recogniser = new Recogniser(_loader, _heard.Add, _time, _log, _shown.Add);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void Recognise_AFixedPhrase_GivesItsCommandAndLogsItsName()
    {
        Assert.Null(_recogniser.Load());
        _loader.Speech.Texts.Enqueue(" Deploy landing gear.");
        var released = _time.GetTimestamp();
        _time.Advance(TimeSpan.FromMilliseconds(240));

        _recogniser.Recognise(new float[16_000], released);

        var commands = Assert.IsType<HeardCommands>(Assert.Single(_heard).Value);
        Assert.Equal("deploy_landing_gear", Assert.Single(commands.Phrases).Name);
        Assert.Equal("Deploy landing gear.", Assert.Single(_shown));
        Assert.Contains("Recognised 240 ms after the release, matched 240 ms after: parts 1, commands deploy_landing_gear", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Recognise_ANearMiss_HandsTheTextOnAndLogsNoWord()
    {
        _recogniser.Load();
        _loader.Speech.Texts.Enqueue("Deploy the zebrafish gear, then quokka.");

        var released = _time.GetTimestamp();
        _time.Advance(TimeSpan.FromMilliseconds(300));

        _recogniser.Recognise(new float[16_000], released);

        var unmatched = Assert.IsType<Unmatched>(Assert.Single(_heard).Value);
        Assert.Equal("Deploy the zebrafish gear, then quokka.", unmatched.Text);

        // The release goes with the text, so that the exchange is bounded from it.
        Assert.Equal(released, unmatched.ReleasedAt);
        var log = _logText.ToString();
        Assert.Contains("parts 2, matched nothing, handed on", log, StringComparison.Ordinal);
        Assert.DoesNotContain("zebrafish", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("quokka", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Deploy", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Recognise_NoSpeech_IsDropped()
    {
        _recogniser.Load();
        _loader.Speech.Texts.Enqueue("[BLANK_AUDIO]");

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.IsType<NoSpeech>(Assert.Single(_heard).Value);
        Assert.Empty(_shown);
        Assert.Contains("no speech, dropped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Unload_WhileAClipIsWithTheModel_ReturnsAtOnceDropsTheClipAndFreesTheModelAfterIt()
    {
        // The exit never waits for a clip (docs/app.md "Shutting Down"), and that clip is not carried out
        // (docs/voice-llm.md "One Exchange").
        _recogniser.Load();
        var speech = _loader.Speech;
        speech.Texts.Enqueue(" Deploy landing gear.");
        var unloaded = false;
        var disposedDuring = true;
        speech.Transcribing = () =>
        {
            unloaded = Task.Run(_recogniser.Unload, TestContext.Current.CancellationToken).Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            disposedDuring = speech.Disposed;
        };

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.True(unloaded);
        Assert.False(disposedDuring);
        Assert.True(speech.Disposed);
        Assert.Empty(_heard);
        Assert.Contains("A clip recognised as the app exits was dropped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Recognise_NotLoaded_DoesNothing()
    {
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Empty(_heard);
    }

    [Theory]
    [InlineData("library", "Voice: the speech-to-text's DLLs are missing")]
    [InlineData("model", "Voice: the speech model is not in the app's folder")]
    [InlineData("check", "Voice: a speech-to-text file failed its check")]
    [InlineData("load", "Voice: the speech-to-text failed to load")]
    public void Load_AProblem_IsTheStatusThatKeepsPushToTalkFromStarting(string why, string text)
    {
        _loader.Problem = why switch
        {
            "library" => new SpeechLibraryMissing(),
            "model" => new SpeechModelMissing(),
            "check" => new SpeechFileFailedCheck(),
            _ => new SpeechModelFailed(),
        };

        var status = _recogniser.Load();

        Assert.NotNull(status);
        Assert.False(status.Value.IsReady);
        Assert.Equal(text, status.Value.Text);
        Assert.Contains("Push-to-talk did not start, since the speech-to-text can't be loaded: ggml-base.en.bin is missing", _logText.ToString(), StringComparison.Ordinal);
    }

    private static readonly PromptNames Names = new(["Lowport", "Kesh Gateway"], ["Anvil Asgard"]);

    [Fact]
    public void Load_NoNames_UsesTheAppsPrompt()
    {
        _recogniser.Load();

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Equal(PhraseTable.Prompt, Assert.Single(_loader.Speech.PromptsHeard));
        Assert.Contains("The speech model's prompt holds 0 of the universe's 0 names", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_NamesGivenBefore_UsesThePromptBuiltFromThem()
    {
        _recogniser.UseNames(Names);

        _recogniser.Load();

        Assert.Equal(PhraseTable.PromptFor(Names.Places, Names.Ships, _loader.Speech.Tokens, 224), _loader.Speech.Prompt);
        Assert.EndsWith("Lowport, Anvil Asgard, Kesh Gateway.", _loader.Speech.Prompt, StringComparison.Ordinal);

        // The log names the counts, never a name (DATA-19).
        var log = _logText.ToString();
        Assert.Contains("The speech model's prompt holds 3 of the universe's 3 names", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Lowport", log, StringComparison.Ordinal);
    }

    [Fact]
    public void UseNames_AfterTheLoad_IsTheNextClipsPrompt()
    {
        _recogniser.Load();
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        _recogniser.UseNames(Names);
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Equal([PhraseTable.Prompt, PhraseTable.PromptFor(Names.Places, Names.Ships, _loader.Speech.Tokens, 224)], _loader.Speech.PromptsHeard);
    }

    [Fact]
    public void UseNames_WhileAClipIsWithTheModel_WaitsForTheNextClip()
    {
        _recogniser.Load();
        var speech = _loader.Speech;
        speech.Transcribing = () => _recogniser.UseNames(Names);

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());
        var during = speech.Prompt;
        speech.Transcribing = null;
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Equal(PhraseTable.Prompt, during);
        Assert.NotEqual(PhraseTable.Prompt, speech.PromptsHeard[1]);
    }

    [Fact]
    public void UseNames_APromptThatFails_KeepsTheOldOneForTheClipAndTriesAgainBeforeTheNext()
    {
        _recogniser.Load();
        var speech = _loader.Speech;
        speech.FailPrompt = true;
        _recogniser.UseNames(Names);

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Equal(PhraseTable.Prompt, speech.PromptsHeard[0]);
        Assert.Equal(PhraseTable.PromptFor(Names.Places, Names.Ships, speech.Tokens, 224), speech.PromptsHeard[1]);
        Assert.Contains("The speech model's prompt was kept, since the new one can't be built: InvalidOperationException", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void UseNames_TheSameNamesAgain_BuildsNoPrompt()
    {
        _recogniser.UseNames(Names);
        _recogniser.Load();

        _recogniser.UseNames(new PromptNames([.. Names.Places], [.. Names.Ships]));
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Single(_logText.ToString().Split('\n'), line => line.Contains("The speech model's prompt holds", StringComparison.Ordinal));
    }

    [Fact]
    public void Unload_FreesTheModelOnce()
    {
        _recogniser.Load();
        var speech = _loader.Speech;

        _recogniser.Unload();
        _recogniser.Unload();

        Assert.True(speech.Disposed);
        Assert.Single(_logText.ToString().Split('\n'), line => line.Contains("The speech model was freed", StringComparison.Ordinal));
    }
}
