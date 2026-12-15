using System.Diagnostics;
using System.Globalization;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;

namespace Mags.ConsoleCommands;

/// <summary>The process's own working set and processor time, so that a test stands in for them.</summary>
internal interface IProcessGauge
{
    /// <summary>The working set in MB, after a full collection, so that garbage not yet collected is not counted.</summary>
    double WorkingSetMegabytes();

    /// <summary>The private bytes committed, in MB, so that memory still held is told apart from a working set not trimmed.</summary>
    double PrivateMegabytes();

    /// <summary>The processor time used so far, over every core.</summary>
    TimeSpan ProcessorTime();
}

/// <summary>The gauge of this process.</summary>
internal sealed class CurrentProcessGauge : IProcessGauge
{
    public double WorkingSetMegabytes()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using var process = Process.GetCurrentProcess();
        return process.WorkingSet64 / (1024.0 * 1024.0);
    }

    public double PrivateMegabytes()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64 / (1024.0 * 1024.0);
    }

    public TimeSpan ProcessorTime()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }
}

/// <summary>
/// <c>mags voice measure</c>: loads voice's speech model in this process, as the background app does, and measures
/// what it adds (docs/app-measuring.md "Measuring"): the working set with it loaded, the CPU idle with it, the time
/// and CPU from a button's release to the text and the command, and the working set and CPU once it is freed again. It
/// prints figures only, with no detail of the PC and nothing that was recognised but the phrase table's names, so that
/// the output can be pasted into an issue.
/// </summary>
/// <param name="wait">Waits out an idle period; a test passes one that only moves its clock.</param>
internal sealed class VoiceMeasure(
    ISpeechLoader speech,
    IProcessGauge gauge,
    TimeProvider time,
    Action<TimeSpan> wait,
    TextWriter output)
{
    /// <summary>The phrase the clip is expected to match, "Deploy landing gear.", so that a wrong recognition is seen.</summary>
    public const string ClipCommand = "deploy_landing_gear";

    /// <summary>The rate the speech-to-text takes its samples at (ADR 0013).</summary>
    public const int SpeechRate = 16_000;

    /// <summary>
    /// Measures, and prints one line a figure. <paramref name="clip"/> is 16 kHz mono samples of a command. Exits 0 when
    /// everything was measured, and 1 when the speech model can't be loaded.
    /// </summary>
    public int Run(float[] clip, TimeSpan idle, int repeats)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentOutOfRangeException.ThrowIfLessThan(repeats, 1);
        var before = gauge.WorkingSetMegabytes();
        var privateBefore = gauge.PrivateMegabytes();
        var idleBefore = IdleCpu(idle);

        ISpeechToText? speechToText = null;
        try
        {
            var start = time.GetTimestamp();
            try
            {
                speechToText = speech.Load();
            }
            catch (SpeechLoadException e)
            {
                output.WriteLine($"The speech-to-text can't be loaded: {e.Message}.");
                return 1;
            }

            var speechLoad = time.GetElapsedTime(start);
            var withSpeech = gauge.WorkingSetMegabytes();
            var idleLoaded = IdleCpu(idle);
            var recognition = Recognise(speechToText, clip, repeats);

            speechToText.Dispose();
            speechToText = null;
            var after = gauge.WorkingSetMegabytes();
            var privateAfter = gauge.PrivateMegabytes();
            var idleAfter = IdleCpu(idle);

            Print((before, privateBefore), idleBefore, speechLoad, withSpeech, idleLoaded, idle, clip.Length, recognition, (after, privateAfter), idleAfter);
            return 0;
        }
        finally
        {
            speechToText?.Dispose();
        }
    }

    /// <summary>The CPU over an idle period, as a share of one core.</summary>
    private double IdleCpu(TimeSpan idle)
    {
        var cpu = gauge.ProcessorTime();
        var start = time.GetTimestamp();
        wait(idle);
        return Share(gauge.ProcessorTime() - cpu, time.GetElapsedTime(start));
    }

    private Recognition Recognise(ISpeechToText speechToText, float[] clip, int repeats)
    {
        var toText = new List<double>();
        var toCommand = new List<double>();
        var matched = 0;
        var cpu = gauge.ProcessorTime();
        var wall = time.GetTimestamp();
        for (var i = 0; i < repeats; i++)
        {
            // The release is when the clip is handed over, as Recogniser times it.
            var released = time.GetTimestamp();
            var text = speechToText.Transcribe(clip);
            toText.Add(time.GetElapsedTime(released).TotalMilliseconds);
            var utterance = PhraseMatcher.Match(text);
            toCommand.Add(time.GetElapsedTime(released).TotalMilliseconds);
            if (utterance is HeardCommands { Phrases: [{ Name: ClipCommand }] })
            {
                matched++;
            }
        }

        return new Recognition(toText, toCommand, matched, Share(gauge.ProcessorTime() - cpu, time.GetElapsedTime(wall)));
    }

    private void Print(
        (double WorkingSet, double Private) start,
        double idleBefore,
        TimeSpan speechLoad,
        double withSpeech,
        double idleLoaded,
        TimeSpan idle,
        int clipSamples,
        Recognition recognition,
        (double WorkingSet, double Private) end,
        double idleAfter)
    {
        var c = CultureInfo.InvariantCulture;
        var before = start.WorkingSet;
        var after = end.WorkingSet;
        output.WriteLine(string.Create(c, $"Before loading: working set {before:F1} MB, private {start.Private:F1} MB, CPU {idleBefore:F2} % of one core over {idle.TotalSeconds:F0} s idle."));
        output.WriteLine(string.Create(c, $"Speech model: loaded in {speechLoad.TotalMilliseconds:F0} ms, working set {withSpeech:F1} MB (+{withSpeech - before:F1})."));
        output.WriteLine(string.Create(c, $"Idle with the model loaded: CPU {idleLoaded:F2} % of one core over {idle.TotalSeconds:F0} s."));
        output.WriteLine(string.Create(c, $"Recognising a {clipSamples / (double)SpeechRate:F1} s clip, {recognition.ToText.Count} times: release to text median {Median(recognition.ToText):F0} ms (max {recognition.ToText.Max():F0}), to the command median {Median(recognition.ToCommand):F0} ms; CPU {recognition.Cpu:F0} % of one core while recognising; {ClipCommand} matched {recognition.Matched} of {recognition.ToText.Count}."));
        output.WriteLine(string.Create(c, $"After freeing it: working set {after:F1} MB ({after - before:+0.0;-0.0} over before loading), private {end.Private:F1} MB ({end.Private - start.Private:+0.0;-0.0}), CPU {idleAfter:F2} % of one core over {idle.TotalSeconds:F0} s idle."));
    }

    internal static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static double Share(TimeSpan cpu, TimeSpan wall) => wall <= TimeSpan.Zero ? 0 : 100 * cpu.TotalSeconds / wall.TotalSeconds;

    private sealed record Recognition(IReadOnlyList<double> ToText, IReadOnlyList<double> ToCommand, int Matched, double Cpu);
}
