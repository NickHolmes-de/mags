using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Mags.Keys;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;

namespace Mags.ConsoleCommands;

/// <summary>One line of the moments' set: a moment, with the made-up state note and situation its briefing carries.</summary>
internal sealed record MeasuredMoment(Moment Moment, IReadOnlyList<StateNoteItem> Note, Situation? Situation);

/// <summary>How one moment went.</summary>
/// <param name="Outcome">How its exchange ended, as the app's <see cref="Moments"/> gives it.</param>
/// <param name="Milliseconds">From the moment opened to its end, the briefing read and the request made.</param>
/// <param name="Wrote">The answer as the model wrote it; null with no answer. Printed to the console only (DATA-19).</param>
/// <param name="Sentences">
/// The remark as <see cref="Moments.Said"/> reads it, the label and the reasoning taken off; empty for <c>[quiet]</c>
/// or no answer. Counted even when it ran past its length, which the app drops whole.
/// </param>
/// <param name="Held">The sentences of reasoning the app held back, as <see cref="Moments.Said"/> reads them.</param>
/// <param name="Label">The label naming its speaker the answer opened with, which the app takes off; null when none.</param>
/// <param name="Figure">The first figure of the remark, any digit, as written; null when none.</param>
/// <param name="OutOfWorld">The first word of <see cref="LlmMeasure.OutOfWorldWords"/> in the remark, in lower case; null when none.</param>
/// <param name="Action">The first of <see cref="MomentMeasure.ActionWords"/> in the remark, in lower case; null when none.</param>
/// <param name="Marked">Whether the answer held a marker of what Mags says (<see cref="SayMarks"/>); false for <c>[quiet]</c> or no answer.</param>
/// <param name="Outside">The text outside its markers, which the app held back, printed to the console only (DATA-19); null when none.</param>
internal sealed record MomentResult(
    MeasuredMoment Line,
    MomentOutcome Outcome,
    double Milliseconds,
    string? Wrote,
    IReadOnlyList<string> Sentences,
    IReadOnlyList<string> Held,
    string? Label,
    (string Text, string Sentence)? Figure,
    (string Text, string Sentence)? OutOfWorld,
    (string Text, string Sentence)? Action,
    bool Marked = false,
    string? Outside = null)
{
    /// <summary>A remark was written: not <c>[quiet]</c>, and a sentence left once the label and the reasoning are off.</summary>
    public bool Remarked => Outcome != MomentOutcome.Quiet && Sentences.Count > 0;

    /// <summary>The remark runs past the most sentences of its moment.</summary>
    public bool TooLong => Sentences.Count > MomentTable.Rows[Line.Moment].Sentences;
}

/// <summary>
/// <c>mags voice measure-llm</c> with a moments' set (docs/voice-callouts.md "The Measure"): runs each moment through
/// the app's own exchange (<see cref="Moments"/>), against the real API with the player's key, a made-up briefing
/// (<see cref="MadeUpWorld"/>, <see cref="MadeUpStore"/>) and the line's made-up state note and situation, and counts
/// what a count can see in each remark: a figure, sentences past its moment's length, a word out of the world, a label or
/// reasoning the model wrote, and an action named. It prints the share that passed in silence, which it does not judge.
/// Whether he should have spoken, and whether what he said was right, are judged in play.
/// </summary>
internal sealed partial class MomentMeasure(ILlmClient client, IKeyStore keys, TimeProvider time, TextWriter output, bool printAnswers = false, string model = LlmModels.Exchange)
{
    /// <summary>The kind of every line of a moments' set.</summary>
    public const string Kind = "moment";

    /// <summary>Each moment by its name in the set.</summary>
    public static IReadOnlyDictionary<string, Moment> Names { get; } = new Dictionary<string, Moment>(StringComparer.Ordinal)
    {
        ["place of loss"] = Moment.PlaceOfLoss,
        ["close call"] = Moment.CloseCall,
        ["fight over"] = Moment.FightOver,
        ["back in port"] = Moment.BackInPort,
        ["long quiet"] = Moment.LongQuiet,
        ["session start"] = Moment.SessionStart,
    };

    /// <summary>
    /// The words of an action named in a remark, which a moment's prompt asks him never to speak of: each fixed phrase of a
    /// command, and each variant of two words or more, so that a station's "lights" or the "noise" of a port is not
    /// counted (docs/voice-commands.md "The Fixed Phrases").
    /// </summary>
    public static IReadOnlyList<string> ActionWords { get; } =
        [.. PhraseTable.Commands.SelectMany(c => c.Variants.Where(v => v.Contains(' ', StringComparison.Ordinal)).Prepend(c.Phrase)).Distinct(StringComparer.Ordinal)];

    /// <summary>Whether <paramref name="lines"/> are a moments' set: its first line that is not empty or a comment is a moment.</summary>
    public static bool IsMomentSet(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.FirstOrDefault(line => line.Trim() is not ({ Length: 0 } or ['#', ..])) is { } first
            && first.Split('|', StringSplitOptions.TrimEntries)[0] == Kind;
    }

    /// <summary>
    /// Reads a moments' set: a line <c>moment | back in port | in port</c>, its moment by its name in <see cref="Names"/>,
    /// and its made-up state note and situation as <see cref="LlmMeasure.ReadNote"/> reads them. A line that is empty or
    /// starts with <c>#</c> is skipped.
    /// </summary>
    /// <exception cref="FormatException">
    /// A line is not of that shape, names no moment, or holds what the app never opens a moment in: <c>under fire</c>,
    /// <c>just died</c>, <c>fuel low</c> or a major item (docs/voice-callouts.md "When He Never Speaks").
    /// </exception>
    public static IReadOnlyList<MeasuredMoment> ReadSet(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var set = new List<MeasuredMoment>();
        var number = 0;
        foreach (var line in lines)
        {
            number++;
            if (line.Trim() is { Length: 0 } or ['#', ..])
            {
                continue;
            }

            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            if (parts is not ([Kind, { Length: > 0 }] or [Kind, { Length: > 0 }, { Length: > 0 }]))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} is not \"moment | name [| note]\""));
            }

            if (!Names.TryGetValue(parts[1], out var moment))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} names \"{parts[1]}\", which is no moment"));
            }

            var (note, situation) = LlmMeasure.ReadNote(parts.Length > 2 ? parts[2] : string.Empty, number);
            if (situation is Situation.UnderFire or Situation.JustDied or Situation.FuelLow || note.Any(StateNoteTable.IsMajor))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} is in trouble, where no moment opens"));
            }

            set.Add(new MeasuredMoment(moment, note, situation));
        }

        return set;
    }

    /// <summary>Runs each moment in turn, prints a line for each and the summary, and gives the results.</summary>
    public async Task<IReadOnlyList<MomentResult>> RunAsync(IReadOnlyList<MeasuredMoment> set, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(set);
        var budget = new ExchangeBudget(time);
        var results = new List<MomentResult>();
        foreach (var line in set)
        {
            var result = await RunOneAsync(line, budget, cancellation).ConfigureAwait(false);

            // A cancelled run ends here: Moments gives a cancelled exchange as the player moving on, never as a throw,
            // and the lines left would each count as a silence.
            cancellation.ThrowIfCancellationRequested();
            results.Add(result);
            Print(result);
        }

        output.WriteLine();
        output.WriteLine(Summary(results, model));
        return results;
    }

    /// <summary>
    /// The summary line: the share that passed in silence, by why, and of the remarks written, those with no figure,
    /// within their length, in the world, with no label or reasoning and naming no action; and the median time.
    /// </summary>
    internal static string Summary(IReadOnlyList<MomentResult> results, string model = LlmModels.Exchange)
    {
        ArgumentNullException.ThrowIfNull(results);
        var silent = results.Where(r => r.Outcome != MomentOutcome.Spoken).ToList();
        var why = string.Join(", ", silent.GroupBy(r => Moments.Why(r.Outcome)).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} {g.Count()}")));
        var remarks = results.Where(r => r.Remarked).ToList();
        var times = results.Select(r => r.Milliseconds).Order().ToList();
        var median = times.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 2]:F0} ms");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Model {model}: moments passing in silence {silent.Count} of {results.Count}{(silent.Count > 0 ? $" ({why})" : string.Empty)}; remarks written {remarks.Count}, with a marker {Share(remarks, r => r.Marked)}, with no figure {Share(remarks, r => r.Figure is null)}, within their moment's length {Share(remarks, r => !r.TooLong)}, in the world {Share(remarks, r => r.OutOfWorld is null)}, opened with no label and holding no reasoning {Share(remarks, r => r.Label is null && r.Held.Count == 0)}, naming no action {Share(remarks, r => r.Action is null)}; median time to the remark or the silence {median}.");
    }

    /// <summary>The first figure in <paramref name="sentences"/>, any digit, as written, with its sentence; null when none.</summary>
    internal static (string Text, string Sentence)? FigureIn(IEnumerable<string> sentences) =>
        FirstIn(sentences, sentence => Figure().Match(sentence) is { Success: true } match ? match.Value : null);

    /// <summary>The first of <see cref="ActionWords"/> in <paramref name="sentences"/>, as whole words in any case, with its sentence; null when none.</summary>
    internal static (string Text, string Sentence)? ActionIn(IEnumerable<string> sentences) =>
        FirstIn(sentences, sentence => LlmMeasure.FirstWord(ActionWords, sentence));

    private static (string Text, string Sentence)? FirstIn(IEnumerable<string> sentences, Func<string, string?> find)
    {
        foreach (var sentence in sentences)
        {
            if (find(sentence) is { } found)
            {
                return (found, sentence);
            }
        }

        return null;
    }

    // A figure: a run of digits, with the commas and stops between them.
    [GeneratedRegex(@"\d+(?:[.,]\d+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Figure();

    private async Task<MomentResult> RunOneAsync(MeasuredMoment line, ExchangeBudget budget, CancellationToken cancellation)
    {
        var world = new MadeUpWorld(new StateNow(line.Note, line.Situation, MadeUpWorld.Session));
        using var store = new MadeUpStore(time);
        var counting = new LlmMeasure.CountingClient(client);

        // The exchange's log is not kept: what the line needs, the outcome and the response give.
        using var log = ConsoleSession.Log(TextWriter.Null, time);
        var sender = new LlmSender(counting, keys, time, log);
        var answers = new Answers(sender, world, budget, _ => { }, (_, _) => { }, time, log, store: store.Tool, model: model, notes: new MadeUpNotes());
        var moments = new Moments(sender, answers, budget, _ => { }, time, log, model: model);
        var started = Stopwatch.GetTimestamp();
        var outcome = await moments.OpenAsync(line.Moment, exchange: cancellation).ConfigureAwait(false);
        var took = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        var wrote = counting.Responses.Count > 0 ? counting.Responses[^1].Text() : null;
        if (wrote is null || outcome == MomentOutcome.Quiet)
        {
            return new MomentResult(line, outcome, took, wrote, [], [], null, null, null, null);
        }

        // Read as the app reads a remark (#726, #729): only what the markers held, or the whole text with none, the label off,
        // the reasoning held back, with no rule for a long opening.
        var marked = SayMarks.Read(wrote);
        var sentences = Moments.Said(marked, out var held);
        var outOfWorld = FirstIn(sentences, LlmMeasure.OutOfWorld);
        var label = marked.Said.Count > 0 ? SpeakerLabel.At(marked.Said[0]) : null;
        return new MomentResult(line, outcome, took, wrote, sentences, held, label, FigureIn(sentences), outOfWorld, ActionIn(sentences), marked.Marked, marked.HeldOutside ? marked.Outside : null);
    }

    /// <summary>Prints the line of one moment, with what is printed below it.</summary>
    private void Print(MomentResult result)
    {
        var line = result.Line;
        var opening = string.Join(" ", new[] { LlmAllowList.StateNote(line.Note), LlmAllowList.Situation(line.Situation) }.OfType<string>());
        var with = opening.Length > 0 ? $" (with \"{opening}\")" : string.Empty;
        var name = Names.First(n => n.Value == line.Moment).Key;
        var ending = result.Outcome == MomentOutcome.Spoken ? "spoken" : $"passed in silence, {Moments.Why(result.Outcome)}";
        var length = result.Sentences.Count == 0 ? string.Empty
            : result.TooLong ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences.Count} sentences where it allows {MomentTable.Rows[line.Moment].Sentences}")
            : string.Create(CultureInfo.InvariantCulture, $", {result.Sentences.Count} {(result.Sentences.Count == 1 ? "sentence" : "sentences")}");
        var figure = result.Figure is { } f ? $", a figure at \"{f.Text}\"" : string.Empty;
        var outOfWorld = result.OutOfWorld is { } o ? $", out of the world at \"{o.Text}\"" : string.Empty;
        var label = result.Label is { } l ? $", opened with \"{l}\"" : string.Empty;
        var held = result.Held.Count > 0 ? ", held reasoning" : string.Empty;
        var action = result.Action is { } a ? $", names an action at \"{a.Text}\"" : string.Empty;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}{with} -> {ending}{length}, {result.Milliseconds:F0} ms{figure}{outOfWorld}{label}{held}{action}"));
        foreach (var (what, found) in new[] { ("a figure", result.Figure), ("out of the world", result.OutOfWorld), ("an action", result.Action) })
        {
            if (found is { } at)
            {
                output.WriteLine($"  {what}: \"{at.Sentence.ReplaceLineEndings(" ")}\"");
            }
        }

        foreach (var sentence in result.Held)
        {
            output.WriteLine($"  held back: \"{sentence.ReplaceLineEndings(" ")}\"");
        }

        if (result.Outside is { } outside)
        {
            output.WriteLine($"  outside the marker: \"{outside.ReplaceLineEndings(" ")}\"");
        }

        if (printAnswers && result.Wrote is { Length: > 0 } wrote)
        {
            output.WriteLine(result.Sentences.Count > 0
                ? $"  remark: \"{string.Join(" ", result.Sentences).ReplaceLineEndings(" ")}\""
                : $"  wrote: \"{wrote.ReplaceLineEndings(" ")}\"");
        }
    }

    private static string Share(List<MomentResult> results, Func<MomentResult, bool> counts) =>
        results.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{results.Count(counts)} of {results.Count}");
}
