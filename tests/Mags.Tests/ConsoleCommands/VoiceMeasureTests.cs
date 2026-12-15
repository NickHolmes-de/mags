using Mags.ConsoleCommands;
using Mags.Tests.Voice;
using Mags.Voice;
using Mags.Voice.Recognition;

namespace Mags.Tests.ConsoleCommands;

public sealed class VoiceMeasureTests : IDisposable
{
    private readonly StringWriter _output = new();
    private readonly Gauge _gauge = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public void Run_SpeechModel_PrintsEachFigureAndFreesIt()
    {
        var speech = new Loader("deploy landing gear");

        var exit = Measure(speech, new float[16_000]);

        Assert.Equal(0, exit);
        var text = _output.ToString();
        Assert.Contains("Speech model: loaded in", text, StringComparison.Ordinal);
        Assert.Contains("deploy_landing_gear matched 3 of 3", text, StringComparison.Ordinal);
        Assert.Contains("After freeing it", text, StringComparison.Ordinal);
        Assert.True(speech.Speech!.Disposed);
    }

    [Fact]
    public void Run_SpeechMissing_Exits1()
    {
        Assert.Equal(1, Measure(new Loader(null), new float[16_000]));
        Assert.Contains("The speech-to-text can't be loaded", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Median_EvenAndOdd() =>
        Assert.Equal((2.0, 2.5), (VoiceMeasure.Median([3, 1, 2]), VoiceMeasure.Median([4, 1, 3, 2])));

    private int Measure(ISpeechLoader speech, float[] clip) =>
        new VoiceMeasure(speech, _gauge, TimeProvider.System, _ => _gauge.Cpu += TimeSpan.FromMilliseconds(1), _output)
            .Run(clip, TimeSpan.FromSeconds(1), repeats: 3);

    private sealed class Gauge : IProcessGauge
    {
        public TimeSpan Cpu { get; set; }

        public double WorkingSetMegabytes() => 20;

        public double PrivateMegabytes() => 10;

        public TimeSpan ProcessorTime() => Cpu;
    }

    /// <summary>A speech-to-text that hears the same text in every clip; with none, its model is missing.</summary>
    private sealed class Loader(string? heard) : ISpeechLoader
    {
        public FakeSpeechToText? Speech { get; private set; }

        public ISpeechToText Load()
        {
            if (heard is null)
            {
                throw new SpeechLoadException(new SpeechModelMissing(), "ggml-base.en.bin is missing");
            }

            Speech = new FakeSpeechToText();
            for (var i = 0; i < 10; i++)
            {
                Speech.Texts.Enqueue(heard);
            }

            return Speech;
        }
    }
}
