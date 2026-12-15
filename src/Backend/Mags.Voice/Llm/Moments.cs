using Mags.Logging;
using Mags.Text;
using Mags.Voice.Speaking;

namespace Mags.Voice.Llm;

/// <summary>How a moment's exchange ended (docs/voice-callouts.md "The Exchange").</summary>
public enum MomentOutcome
{
    /// <summary>A remark was queued to be spoken; the speaker logs what of it was.</summary>
    Spoken,

    /// <summary>Mags wrote <c>[quiet]</c>.</summary>
    Quiet,

    /// <summary>The answer was empty, or only a label or reasoning.</summary>
    NoText,

    /// <summary>The answer ran past the moment's length, and was dropped whole.</summary>
    TooLong,

    /// <summary>No key was set, so no request was made.</summary>
    NoKey,

    /// <summary>Fewer than <see cref="Moments.Leave"/> of the hour's exchanges remained, so no request was made.</summary>
    Paused,

    /// <summary>The request failed or was refused.</summary>
    RequestFailed,

    /// <summary>The exchange's 30 seconds passed.</summary>
    TimedOut,

    /// <summary>The player moved on, which ended the exchange.</summary>
    MovedOn,

    /// <summary>The exchange failed in any other way.</summary>
    Failed,
}

/// <summary>
/// A moment's exchange (docs/voice-callouts.md "Mags's Moments"): at a moment the code opens, one request with no
/// tools, so that nothing it returns can act in the game (GAME-11, GAME-15) and no query brings in text from the game,
/// carrying the briefing an answer carries and the moment's fixed line, whose answer is a remark of Mags's or silence.
/// The remark is spoken last in the speaker's queue with the exchange's token, and held as his last answer, unasked,
/// once its first sentence is heard (DATA-31, #719). Silence is the fallback: with no key, past the bound, on a failure, a timeout, <c>[quiet]</c>, an
/// empty answer or one too long, nothing is said and no fixed line is shown, since nobody asked. The log names how it ended,
/// never the moment or a word (DATA-19).
/// </summary>
/// <param name="answers">Reads the briefing of the moment, as an answer's exchange reads it.</param>
/// <param name="say">Queues the remark to be spoken.</param>
/// <param name="followUps">Holds the remark as Mags's last answer, unasked; null holds nothing.</param>
/// <param name="transcribe">Takes the exchange's line of the transcript, given only by a build published with it (DATA-30).</param>
/// <param name="model">The model the request is sent to: the answers' (docs/voice-llm-models.md "The Model for Each Job").</param>
public sealed class Moments(
    LlmSender sender,
    Answers answers,
    ExchangeBudget budget,
    Action<Saying> say,
    TimeProvider time,
    AppLog log,
    FollowUps? followUps = null,
    Action<TranscriptLine>? transcribe = null,
    string model = LlmModels.Exchange)
{
    /// <summary>The output cap of a moment's request, under CLOUD-6's.</summary>
    public const int MaxTokens = 200;

    /// <summary>The hour's exchanges that must remain for a moment to make its request (docs/voice-callouts.md "The Bounds").</summary>
    public const int Leave = 10;

    /// <summary>What Mags writes to say nothing, read anywhere in the answer, in any case.</summary>
    public const string Quiet = "[quiet]";

    /// <summary>The line of the app's log as a moment opens, never which (DATA-19).</summary>
    public const string OpenedLine = "A moment opened";

    /// <summary>
    /// The line of the app's log as a remark is queued, never its words (DATA-19); the speaker's line of the Remark text
    /// it spoke says whether it was heard.
    /// </summary>
    public const string SpokenLine = "A remark was queued";

    /// <summary>The line of the app's log as a moment passes in silence, followed by why.</summary>
    public const string SilenceLine = "A moment passed in silence";

    /// <summary>
    /// The system prompt of a moment (docs/voice-callouts.md "The Exchange"): the persona, then that nobody asked, that
    /// nothing is often right and how to say it, the lengths, what a remark never holds, the briefing's sentence as an
    /// answer's prompt has it, and a situation's sentence of its own. One prompt for every moment, so that it is cached
    /// as one.
    /// </summary>
    public const string SystemPrompt =
        Answers.Persona +
        "Nobody has asked you anything: the last line of the first message names a moment aboard, and you may say one thing a crew mate would say at it, or nothing, and nothing is often right. " +
        "To say nothing, write " + Quiet + " alone, with no marker. " +
        "A remark is a line said in passing, never a speech: the marker holds one sentence and never a second, even where there is much to say, or up to three at a long quiet in port, where a fragment of your past is welcome, as the moment's line ends by saying; a remark longer than that is never heard. " +
        "Use plain spoken English, with no lists and no markup but the marker. " +
        "At a moment you do nothing and were given no figure: give no figure; never say what you are doing or will do, the books, the charts and the stores included; say nothing of how the ship has held up, since you were told nothing of it; and never say the moment back as a report, such as \"you've landed\". " +
        "A line Not well now is for you to know, never to say: leave out everything it names, even in passing, since the player sees it on the board. " +
        Answers.BriefingSentence +
        SituationSentence;

    /// <summary>
    /// The moments' sentence on the situation (docs/voice-llm-briefing.md "The Situation"): the registers a moment can
    /// open in, since none opens in trouble, each setting only how he speaks. The answers' sentence is not used, since
    /// its "in port, up to five sentences" ran every remark past its moment's length (#728).
    /// </summary>
    public const string SituationSentence =
        "A line Now in the first message sets only how you speak, never what you say nor how long, which the moment's line sets: just paid or in port, easy, a wry clause welcome; in flight or on foot, as usual; never say it back, and never turn it into advice. ";

    /// <summary>
    /// Runs the exchange of <paramref name="moment"/>, bounded by 30 seconds and ended by <paramref name="exchange"/>
    /// as a player's is, and queues its remark, if any. Returns how it ended, which it has logged.
    /// </summary>
    /// <param name="stillDue">Asked by the speaker just before the remark is shown, which is dropped when it says no; none shows it.</param>
    public async Task<MomentOutcome> OpenAsync(Moment moment, Func<bool>? stillDue = null, CancellationToken exchange = default)
    {
        log.Info(OpenedLine);
        var started = time.GetUtcNow();
        var run = new Run();
        MomentOutcome outcome;
        try
        {
            outcome = await RunAsync(moment, run, stillDue, exchange).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // Any failure the narrow catches don't name is silence too, logged by its type alone (DATA-6).
            log.Error("A moment's exchange failed", e);
            outcome = MomentOutcome.Failed;
        }

        var ending = outcome == MomentOutcome.Spoken ? SpokenLine : $"{SilenceLine}: {Why(outcome)}";
        log.Info(ending);
        if (transcribe is not null)
        {
            try
            {
                transcribe(new TranscriptLine(
                    started,
                    time.GetUtcNow(),
                    "moment",
                    LlmAllowList.Moment(moment),
                    run.Request?.Model,
                    TranscriptLine.MessagesOf(run.Request, run.Response),
                    run.Response is { } response ? [new(run.Took, response.InputTokens, response.CacheReadTokens, response.CacheWriteTokens, response.OutputTokens, response.StopReason)] : [],
                    run.Said,
                    [],
                    ending));
            }
            catch (Exception e)
            {
                log.Error("A line of the transcript could not be written", e);
            }
        }

        return outcome;
    }

    /// <summary>What a moment that passed in silence logs as why.</summary>
    public static string Why(MomentOutcome outcome) => outcome switch
    {
        MomentOutcome.Spoken => "a remark was spoken",
        MomentOutcome.Quiet => Quiet,
        MomentOutcome.NoText => "no text",
        MomentOutcome.TooLong => "too long",
        MomentOutcome.NoKey => "no key",
        MomentOutcome.Paused => "the hourly bound",
        MomentOutcome.RequestFailed => "failed",
        MomentOutcome.TimedOut => "timed out",
        MomentOutcome.MovedOn => "the player moved on",
        MomentOutcome.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    /// <summary>
    /// The sentences of <paramref name="text"/> as they would be spoken: only what its markers hold, or the whole text
    /// when it has none (<see cref="SayMarks"/>), then the speaker's label and the reasoning taken off, as an answer's
    /// are (docs/voice-llm.md "The Crew Member"), and a sentence with no letter or digit left out.
    /// </summary>
    /// <param name="heldBack">The sentences of reasoning taken off, in order, each without its label; empty when none.</param>
    public static IReadOnlyList<string> Said(string text, out IReadOnlyList<string> heldBack) =>
        Said(SayMarks.Read(text), out heldBack);

    /// <summary>The sentences of a text read for its markers as they would be spoken (<see cref="Said(string, out IReadOnlyList{string})"/>).</summary>
    public static IReadOnlyList<string> Said(MarkedText marked, out IReadOnlyList<string> heldBack)
    {
        ArgumentNullException.ThrowIfNull(marked);
        var held = new List<string>();
        heldBack = held;
        var reader = new ReasoningReader(preamble: false);
        var said = new List<string>();
        // Each marker's close ends a sentence.
        foreach (var sentence in marked.Said.SelectMany(Sentence.Split))
        {
            if (!sentence.Any(char.IsLetterOrDigit))
            {
                continue;
            }

            var read = reader.Read(sentence);
            if (read.Held)
            {
                held.Add(read.Text);
            }

            if (read.Spoken)
            {
                said.Add(read.Text);
            }
        }

        return said;
    }

    private async Task<MomentOutcome> RunAsync(Moment moment, Run run, Func<bool>? stillDue, CancellationToken exchange)
    {
        if (exchange.IsCancellationRequested)
        {
            return MomentOutcome.MovedOn;
        }

        if (!sender.HasKey())
        {
            return MomentOutcome.NoKey;
        }

        if (!budget.TryStart(Leave))
        {
            return MomentOutcome.Paused;
        }

        using var timeout = new CancellationTokenSource(Answers.ExchangeTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, exchange);
        try
        {
            var briefing = await answers.BriefingAsync(linked.Token).ConfigureAwait(false);
            var opening = $"{Answers.Today(time)} {(briefing is null ? string.Empty : briefing + " ")}{LlmAllowList.Moment(moment)}";
            run.Request = new LlmRequest(model, MaxTokens, SystemPrompt, [], [new("user", [new TextBlock(opening)])], ToolChoiceNone: false);
            var sentAt = time.GetTimestamp();
            run.Response = await sender.SendAsync(run.Request, null, linked.Token).ConfigureAwait(false);
            run.Took = (long)time.GetElapsedTime(sentAt).TotalMilliseconds;
        }
        catch (OperationCanceledException) when (exchange.IsCancellationRequested)
        {
            return MomentOutcome.MovedOn;
        }
        catch (OperationCanceledException)
        {
            return MomentOutcome.TimedOut;
        }
        catch (LlmException)
        {
            // The sender has logged its failure.
            return MomentOutcome.RequestFailed;
        }

        var text = run.Response.Text();
        if (text.Contains(Quiet, StringComparison.OrdinalIgnoreCase))
        {
            return MomentOutcome.Quiet;
        }

        var marked = SayMarks.Read(text);
        Answers.LogMarks(log, marked);
        var said = Said(marked, out var heldBack);
        if (heldBack.Count > 0)
        {
            log.Info(Answers.ReasoningLine);
        }

        if (said.Count == 0)
        {
            return MomentOutcome.NoText;
        }

        // Checked whole before any of it is spoken, and dropped, never cut, since a remark cut short may say the wrong thing.
        if (said.Count > MomentTable.Rows[moment].Sentences)
        {
            return MomentOutcome.TooLong;
        }

        if (exchange.IsCancellationRequested)
        {
            return MomentOutcome.MovedOn;
        }

        run.Said = said;
        // A marker's close ended its sentence, so a stop keeps it ended once joined; text with no marker is joined as written.
        var remark = string.Join(" ", marked.Marked ? said.Select(SayMarks.Ended) : said);

        // Held for a follow-up only once its first sentence is heard, so that a remark dropped unheard, behind an answer
        // or a debrief or by a press, is never read into the next exchange as said; its five minutes start then.
        say(new TextSaying(remark, SpeechPriority.Remark, () => followUps?.Remarked(remark), stillDue, exchange));
        return MomentOutcome.Spoken;
    }

    /// <summary>What the exchange sent and was answered, for its line of the transcript.</summary>
    private sealed class Run
    {
        public LlmRequest? Request { get; set; }

        public LlmResponse? Response { get; set; }

        public long Took { get; set; }

        public IReadOnlyList<string> Said { get; set; } = [];
    }
}
