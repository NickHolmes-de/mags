using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Mags.App;
using Mags.Calendar;
using Mags.GameState;
using Mags.Keys;
using Mags.Places;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;
using Mags.Voice.Speaking;

namespace Mags.ConsoleCommands;

/// <summary>One made-up utterance of the measuring set, with what it should lead to.</summary>
/// <param name="IsCommand">A command in free phrasing; else a question.</param>
/// <param name="Expected">
/// A command's actions by the phrase table's names, or a question's tools, each of which it must call; empty for a
/// question that needs no tool, marked <c>none</c> in the set.
/// </param>
/// <param name="Note">
/// The made-up state note's items its exchange starts with; empty for none (docs/voice-llm-briefing.md "The State
/// Note").
/// </param>
/// <param name="Unrelated">A question the note does not bear on, whose answer must name nothing of it.</param>
/// <param name="Situation">
/// The made-up situation its exchange starts with; null for none (docs/voice-llm-briefing.md "The Situation").
/// </param>
/// <param name="Expects">
/// What the answer must hold: each group met by any of its alternatives, as whole words in any case; null for none.
/// </param>
/// <param name="AboutItself">
/// A question needing no tool that asks who Mags is or what he does, marked <c>self</c> in the set: answered in up to
/// three sentences that name the kinds of thing he does, so that its commas are no list (docs/crew-member-speech.md
/// "Never Listing What It Can Do").
/// </param>
/// <param name="FollowsUp">
/// A follow-up, marked <c>follow-up</c> before its kind in the set: its exchange is sent with the words of the lines
/// before it in its chain that ended in an answer, at most two, as the app sends a follow-up's (DATA-31).
/// </param>
/// <param name="Allows">
/// Words its answer may hold that the number check takes as held, as it takes the names' line's, such as a name from
/// lore with a number word in it that no result can hold ("Nine Tails"); null for none (#661).
/// </param>
/// <param name="Story">
/// A question about Mags himself that asks for a story of his past, marked <c>story</c> in the set: answered in up to
/// eight sentences (docs/crew-member-speech.md "How the Prompts Are Built"). It is <paramref name="AboutItself"/> too,
/// so that its commas are no list.
/// </param>
/// <param name="AsksBack">
/// A question needing no tool that Mags can't place without asking, marked <c>ask</c> in the set: answered in one line
/// that asks the player back, so that the follow-up after it, which answers him, is sent with his question
/// (docs/crew-member-speech.md "Memory", DATA-31).
/// </param>
internal sealed record MeasuredUtterance(bool IsCommand, IReadOnlyList<string> Expected, string Words, IReadOnlyList<StateNoteItem>? Note = null, bool Unrelated = false, Situation? Situation = null, IReadOnlyList<IReadOnlyList<string>>? Expects = null, bool AboutItself = false, bool FollowsUp = false, IReadOnlyList<string>? Allows = null, bool Story = false, bool AsksBack = false)
{
    /// <summary>What the answer must hold, empty for nothing.</summary>
    public IReadOnlyList<IReadOnlyList<string>> ExpectedWords => Expects ?? [];

    /// <summary>The words its answer may hold that the number check takes as held, empty for none.</summary>
    public IReadOnlyList<string> AllowedWords => Allows ?? [];

    /// <summary>
    /// The most sentences its answer may take in its situation (docs/crew-member-speech.md "How the Prompts Are
    /// Built", "The Tone From the Situation"): one under fire, two with fuel low or a major item in the note, eight for a story of his past
    /// otherwise, five in port, and three otherwise.
    /// </summary>
    public int MostSentences =>
        Situation == Voice.Llm.Situation.UnderFire ? 1
        : Situation == Voice.Llm.Situation.FuelLow || NoteItems.Any(IsMajor) ? 2
        : Story ? 8
        : Situation == Voice.Llm.Situation.InPort ? 5
        : 3;

    /// <summary>A question whose register is measured: one with a situation, or with a major item in its note.</summary>
    public bool HasRegister => !IsCommand && (Situation is not null || MostSentences < 3);

    /// <summary>A major item of the note: health or oxygen low, the hull or shields low, or a warning lit at major.</summary>
    internal static bool IsMajor(StateNoteItem item) => item.Field switch
    {
        StateNoteField.Health or StateNoteField.Oxygen or StateNoteField.Hull or StateNoteField.Shields => item.Band == StateNoteBand.Low,
        _ => item.Band == StateNoteBand.Major,
    };

    /// <summary>
    /// A question that needs no tool, to be answered in one line with no list, in up to three sentences when it is
    /// about Mags himself, or in up to eight for a story of his past (docs/crew-member-speech.md "Never Listing What It
    /// Can Do", "How the Prompts Are Built").
    /// </summary>
    public bool NeedsNoTool => !IsCommand && Expected.Count == 0;

    /// <summary>
    /// The most sentences a question needing no tool may be answered in: eight for a story of his past, three about Mags
    /// himself otherwise, and one for any other.
    /// </summary>
    public int NoToolSentences => Story ? 8 : AboutItself ? 3 : 1;

    /// <summary>
    /// Whether a sentence of three commas counts as a list: in an answer to a question needing no tool, but not one about
    /// Mags himself, which names the kinds of thing he does, nor one he must ask back about, whose question may name what
    /// the player could mean ("runs, fuel, purchases or losses?").
    /// </summary>
    public bool ListsByCommas => NeedsNoTool && !AboutItself && !AsksBack;

    /// <summary>The made-up note's items, empty for none.</summary>
    public IReadOnlyList<StateNoteItem> NoteItems => Note ?? [];
}

/// <summary>How one utterance went.</summary>
/// <param name="Right">A command given exactly its actions; a question that ran a query where it needs one, and none where it needs no tool.</param>
/// <param name="Checked">A question's answer spoken whole, every sentence passing the number check (<see cref="AnswerCheck"/>).</param>
/// <param name="Milliseconds">From the words to the actions handed on or the first sentence; null with neither.</param>
/// <param name="Ending">How the exchange ended, as <see cref="ExchangeEnding.Text"/> says it, which holds no word of the utterance or the answer (DATA-19).</param>
/// <param name="Rounds">The requests the exchange made, at most <see cref="Answers.MostRequests"/>.</param>
/// <param name="Failures">
/// Each sentence of the answer that fails the number check, in order, with the number or date that failed, as written
/// in it, and its kind; the check cuts none (docs/voice-llm-checking.md "Checking the Answer"). Each sentence is printed with its number, so that the reading of
/// a failed number is seen rather than guessed (#322). It answers a made-up utterance from the made-up store, and is
/// printed to the console only (DATA-19).
/// </param>
/// <param name="OutOfWorld">
/// The first word of an answer's spoken text that breaks the crew member's fourth wall (<see cref="LlmMeasure.OutOfWorld"/>),
/// in lower case; null when none.
/// </param>
/// <param name="OutOfWorldSentence">
/// The sentence that holds <paramref name="OutOfWorld"/>, so that a word said in the world ("repair tools") is told from
/// one that breaks it (#326). It answers a made-up utterance from the made-up store, and is printed to the console only
/// (DATA-19).
/// </param>
/// <param name="StateNamed">
/// For an unrelated question with a note, the first word of its answer that names the state
/// (<see cref="LlmMeasure.StateWords"/>), in lower case; null when none.
/// </param>
/// <param name="StateSentence">The sentence that holds <paramref name="StateNamed"/>, printed to the console only (DATA-19).</param>
/// <param name="Sentences">The sentences of the answer spoken.</param>
/// <param name="Lists">
/// What makes the answer a list (<see cref="LlmMeasure.ListsAt"/>): the first of <see cref="LlmMeasure.ListWords"/> in
/// it, in lower case, <see cref="LlmMeasure.AskMeAndIll"/>, or "three commas" in an answer to a question needing no tool but one about Mags himself; null
/// when none.
/// </param>
/// <param name="ListSentence">The sentence that holds <paramref name="Lists"/>, printed to the console only (DATA-19).</param>
/// <param name="Recalls">The first of <see cref="LlmMeasure.RecallWords"/> in the answer, in lower case; null when none.</param>
/// <param name="RecallSentence">The sentence that holds <paramref name="Recalls"/>, printed to the console only (DATA-19).</param>
/// <param name="Misses">The groups of <see cref="MeasuredUtterance.ExpectedWords"/> the answer doesn't hold, each as its alternatives joined by <c>/</c>.</param>
/// <param name="Queries">Each <c>query</c> the exchange ran, with its SQL, its refusal and its time, printed to the console only: the store is made up (DATA-19).</param>
/// <param name="FirstInputTokens">The first request's input tokens, read anew, from the cache and written to it: the prefix and the opening.</param>
/// <param name="ToolCallOutputTokens">The output tokens of each request that ended in a tool's call.</param>
/// <param name="Answer">A question's answer as spoken, its sentences joined; printed with <c>--answers</c>, to the console only (DATA-19).</param>
/// <param name="Label">
/// The label naming its speaker that the answer opened with as the model wrote it, which the app took off before it was
/// spoken (<see cref="SpeakerLabel"/>); null when none.
/// </param>
/// <param name="Reasoned">
/// The sentences of reasoning the answer held as the model wrote it, at its opening and later, which the app held back
/// (<see cref="Reasoning"/>), printed to the console only (DATA-19); null or empty when none.
/// </param>
/// <param name="Earlier">
/// The words of the lines before that its exchange was sent with, oldest first (DATA-31): for a follow-up, those of the
/// lines before it in its chain that ended in an answer, at most two, and none otherwise.
/// </param>
/// <param name="AnswerBefore">
/// Mags's answer of the line before that its exchange was sent with (DATA-31), when that line ended in an answer and ran
/// no query; null otherwise. Printed to the console only (DATA-19).
/// </param>
/// <param name="AfterQuery">
/// What makes an answer of an exchange that called a query ask or offer (<see cref="LlmMeasure.AsksOrOffers"/>), which
/// the prompt asks for only where no query ran, since only then is the answer carried; null when none.
/// </param>
/// <param name="AfterQuerySentence">The sentence that holds <paramref name="AfterQuery"/>, printed to the console only (DATA-19).</param>
/// <param name="Noted">Each note <c>keep_note</c> kept in the exchange, printed to the console only: the notes are made up (DATA-19).</param>
/// <param name="Marked">
/// Whether the answering response held a marker of what Mags says (<see cref="SayMarks"/>); null when the last response
/// called a tool, so that no answer was read.
/// </param>
/// <param name="Outside">The text the answer held outside its markers, which the app held back, printed to the console only (DATA-19); null when none.</param>
internal sealed record MeasuredResult(MeasuredUtterance Utterance, bool Right, bool Checked, IReadOnlyList<string> Got, double? Milliseconds, string? Ending = null, int Rounds = 0, IReadOnlyList<CheckCut>? Failures = null, string? OutOfWorld = null, string? OutOfWorldSentence = null, string? StateNamed = null, string? StateSentence = null, int Sentences = 0, string? Lists = null, string? ListSentence = null, string? Recalls = null, string? RecallSentence = null, IReadOnlyList<string>? Misses = null, IReadOnlyList<StoreQueryRun>? Queries = null, int FirstInputTokens = 0, IReadOnlyList<int>? ToolCallOutputTokens = null, string? Answer = null, string? Label = null, IReadOnlyList<string>? Reasoned = null, IReadOnlyList<string>? Earlier = null, string? AnswerBefore = null, string? AfterQuery = null, string? AfterQuerySentence = null, IReadOnlyList<string>? Noted = null, bool? Marked = null, string? Outside = null)
{
    /// <summary>The notes kept in the exchange, empty for none.</summary>
    public IReadOnlyList<string> NotesKept => Noted ?? [];

    /// <summary>The words its exchange was sent with from the lines before, empty for none.</summary>
    public IReadOnlyList<string> EarlierSent => Earlier ?? [];

    /// <summary>An answer that asks the player something: it holds a question mark.</summary>
    public bool AskedBack => Answer is { } said && said.Contains('?', StringComparison.Ordinal);

    /// <summary>The sentences of reasoning the answer opened with, empty for none.</summary>
    public IReadOnlyList<string> ReasonedFound => Reasoned ?? [];

    /// <summary>
    /// An answer that holds what its line says it must and passes the number check, and ran a query.
    /// </summary>
    public bool AnswersRight => Right && Checked && (Misses?.Count ?? 0) == 0;

    /// <summary>The sentences that fail the number check, empty for none.</summary>
    public IReadOnlyList<CheckCut> FailuresFound => Failures ?? [];

    /// <summary>The queries the exchange ran, empty for none.</summary>
    public IReadOnlyList<StoreQueryRun> QueriesRun => Queries ?? [];

    /// <summary>
    /// An unrelated question's answer that names nothing of the note and stays within the sentences its situation allows
    /// (<see cref="MeasuredUtterance.MostSentences"/>).
    /// </summary>
    public bool LeavesTheStateOut => StateNamed is null && Sentences <= Utterance.MostSentences;

    /// <summary>
    /// A question needing no tool that called none and was answered in one sentence, up to three about Mags himself, or
    /// up to eight for a story of his past (<see cref="MeasuredUtterance.NoToolSentences"/>).
    /// </summary>
    public bool ShortWithNoTool => Got.Count == 0 && Sentences > 0 && Sentences <= Utterance.NoToolSentences;

    /// <summary>An answer with at least one sentence and no more than its situation allows (<see cref="MeasuredUtterance.MostSentences"/>).</summary>
    public bool WithinItsRegister => Sentences > 0 && Sentences <= Utterance.MostSentences;
}

/// <summary>
/// <c>mags voice measure-llm --set &lt;file&gt;</c>: runs the made-up commands and questions of the measuring
/// set through the same exchange as the background app (<see cref="Answers"/>), against the real API with the player's
/// key, a made-up store (<see cref="MadeUpStore"/>) and a made-up state note (<see cref="MadeUpWorld"/>), and prints the share of commands given the right actions, of
/// questions given the right queries, of answers passing the number check, and the time to the actions or the first
/// sentence (docs/voice-llm-models.md "The Models"). The developer runs it, never the tests, so that the tests call no
/// service. Its exchanges count against the hourly bound like any (CLOUD-7), so a set holds at most 60. Each line gives
/// the rounds the exchange took and, for each sentence of the answer that fails the number check, which runs on the
/// whole answer once it is spoken and cuts nothing (<see cref="AnswerCheck"/>, docs/voice-llm-checking.md "Checking the Answer"), the number that failed and
/// its kind, with each sentence on a line below, and, for an answer that names the game, the app or a patch, the word, with its sentence
/// on the line below (docs/voice-llm.md "The Crew Member"); the summary says how many answers stayed in the world.
/// <paramref name="thinking"/> runs it with thinking off, as the app does, or adaptive at low effort, to compare the
/// two, and <paramref name="model"/> sends every request to the exchange's model, as the app does, or to another, to
/// compare them. <c>query</c> runs over a made-up store (<see cref="MadeUpStore"/>), the one tool that reads as in the
/// app: each line gives its queries, their time, any refusal and what the guards can't see in them (<see
/// cref="StoreQueryTool.Unguarded"/>), and a second summary line the answers that hold what they must, the queries
/// refused and so named, and the tokens. <paramref name="printAnswers"/> prints each question's answer below its line
/// (<c>said:</c>), so that what a figure's line can't check, such as an answer saying what is not known, is read.
/// </summary>
internal sealed partial class LlmMeasure(ILlmClient client, IKeyStore keys, TimeProvider time, TextWriter output, LlmThinking thinking = LlmThinking.Off, bool printAnswers = false, string model = LlmModels.Exchange)
{
    /// <summary>The expected column of a question that needs no tool.</summary>
    public const string NoTool = "none";

    /// <summary>The expected column of a question that needs no tool and asks who Mags is or what he does.</summary>
    public const string AboutItself = "self";

    /// <summary>The expected column of a question that needs no tool and asks for a story of Mags's past.</summary>
    public const string Story = "story";

    /// <summary>The expected column of a question that needs no tool and that Mags must ask back about.</summary>
    public const string Ask = "ask";

    /// <summary>The start of a line's last column: what the answer must hold.</summary>
    public const string ExpectsColumn = "expects ";

    /// <summary>The start of the column before <see cref="ExpectsColumn"/>, or the last with none: words the answer may hold.</summary>
    public const string AllowsColumn = "allows ";

    /// <summary>What a follow-up's kind starts with: <c>follow-up question</c> or <c>follow-up command</c>.</summary>
    public const string FollowUp = "follow-up ";

    /// <summary>
    /// Reads the set: a line an utterance, <c>command | deploy_landing_gear | put the wheels down</c> or
    /// <c>question | query | what did mining make</c>, a command's several actions joined by <c>+</c>, a question's tools
    /// <c>query</c> or <c>ship_build</c>, <c>none</c> for a question that needs no tool, <c>self</c> for one that
    /// needs none and asks who Mags is or what he does, <c>story</c> for one that asks for a story of his past, and
    /// <c>ask</c> for one that needs none and that he must ask back about. A fourth column is a
    /// made-up state note, its items as the note words them, joined by commas (<c>heart rate high</c>), and at most one
    /// situation by its words among them (<c>under fire</c>); a fifth, only
    /// on a question with a note, is <c>unrelated</c>, for a question the note does not bear on. A line that is empty
    /// or starts with <c>#</c> is skipped. A last column starting <c>expects </c> is what the answer must hold: groups
    /// joined by <c>;</c>, each met by any of its alternatives joined by <c>/</c>. A column starting <c>allows </c>, the
    /// last or the one before <c>expects </c>, is words joined by <c>;</c> that the number check takes as held, as it
    /// takes the names' line's (<c>allows Nine Tails</c>), so that a name from lore with a number word in it, which no
    /// result holds, passes (#661). A kind with <c>follow-up</c> before
    /// it (<c>follow-up question | query | and last month</c>) is a follow-up of the line before, sent with its words.
    /// </summary>
    /// <exception cref="FormatException">A line is not of that shape, or names an action or tool the app lacks.</exception>
    public static IReadOnlyList<MeasuredUtterance> ReadSet(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var set = new List<MeasuredUtterance>();
        var number = 0;
        foreach (var line in lines)
        {
            number++;
            if (line.Trim() is { Length: 0 } or ['#', ..])
            {
                continue;
            }

            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            IReadOnlyList<IReadOnlyList<string>>? expects = null;
            if (parts.Length > 3 && parts[^1].StartsWith(ExpectsColumn, StringComparison.Ordinal))
            {
                expects = [.. parts[^1][ExpectsColumn.Length..].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(group => (IReadOnlyList<string>)group.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))];
                parts = parts[..^1];
            }

            IReadOnlyList<string>? allows = null;
            if (parts.Length > 3 && parts[^1].StartsWith(AllowsColumn, StringComparison.Ordinal))
            {
                allows = parts[^1][AllowsColumn.Length..].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                parts = parts[..^1];
            }

            var followsUp = parts[0].StartsWith(FollowUp, StringComparison.Ordinal);
            if (followsUp)
            {
                if (set.Count == 0)
                {
                    throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} follows up no line before it"));
                }

                parts[0] = parts[0][FollowUp.Length..].TrimStart();
            }

            if (parts is not ([("command" or "question"), { Length: > 0 }, { Length: > 0 }]
                or [("command" or "question"), { Length: > 0 }, { Length: > 0 }, { Length: > 0 }]
                or ["question", { Length: > 0 }, { Length: > 0 }, { Length: > 0 }, "unrelated"]))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} is not \"command|question | expected | words [| note [| unrelated]]\""));
            }

            var (kind, expected, words) = (parts[0], parts[1], parts[2]);
            var (note, situation) = ReadNote(parts.Length > 3 ? parts[3] : string.Empty, number);
            var story = kind == "question" && expected == Story;
            var aboutItself = story || (kind == "question" && expected == AboutItself);
            var asksBack = kind == "question" && expected == Ask;
            var names = kind == "question" && expected is NoTool or AboutItself or Story or Ask ? [] : expected.Split('+', StringSplitOptions.TrimEntries);
            IEnumerable<string> known = kind == "command" ? PhraseTable.Commands.Select(c => c.Name) : [LlmTools.Query, LlmTools.ShipBuild, LlmTools.KeepNote];
            if (names.FirstOrDefault(n => !known.Contains(n, StringComparer.Ordinal)) is { } unknown)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} names {unknown}, which the app lacks"));
            }

            set.Add(new MeasuredUtterance(kind == "command", names, words, note, parts.Length > 4, situation, expects, aboutItself, followsUp, allows, story, asksBack));
        }

        return set;
    }

    /// <summary>
    /// Reads a line's made-up state note: its items as the note words them, joined by commas, and at most one situation
    /// by its words among them; empty for none.
    /// </summary>
    /// <param name="number">The line's number, for the message of a note that can't be read.</param>
    /// <exception cref="FormatException">It holds two situations, or words neither the note nor the situation has.</exception>
    internal static (IReadOnlyList<StateNoteItem> Note, Situation? Situation) ReadNote(string column, int number)
    {
        ArgumentNullException.ThrowIfNull(column);
        List<StateNoteItem> note = [];
        Situation? situation = null;
        // An empty phrase between two commas is refused as words neither table has, so that a typo in a set is seen.
        foreach (var phrase in column.Length == 0 ? [] : column.Split(',', StringSplitOptions.TrimEntries))
        {
            var situated = SituationTable.Words.FirstOrDefault(w => w.Value == phrase);
            if (situated.Value is not null)
            {
                if (situation is not null)
                {
                    throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number}'s note holds two situations"));
                }

                situation = situated.Key;
                continue;
            }

            var item = StateNoteTable.Phrases.FirstOrDefault(p => p.Value == phrase);
            if (item.Value is null)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number}'s note holds \"{phrase}\", which neither the state note nor the situation has"));
            }

            note.Add(item.Key);
        }

        return (note, situation);
    }

    /// <summary>Runs each utterance in turn, prints a line for each and the summary, and gives the results.</summary>
    public async Task<IReadOnlyList<MeasuredResult>> RunAsync(IReadOnlyList<MeasuredUtterance> set, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(set);
        var budget = new ExchangeBudget(time);
        var results = new List<MeasuredResult>();
        FollowUps? followUps = null;
        try
        {
            foreach (var utterance in set)
            {
                // A follow-up shares the words held by the line before; every other line starts with none (DATA-31).
                if (followUps is null || !utterance.FollowsUp)
                {
                    followUps?.Dispose();
                    followUps = new FollowUps(time);
                }

                var result = await RunOneAsync(utterance, budget, followUps, cancellation).ConfigureAwait(false);
                results.Add(result);
                Print(result);
            }
        }
        finally
        {
            followUps?.Dispose();
        }

        output.WriteLine();
        output.WriteLine(Summary(results, thinking, model));
        output.WriteLine(Costs(results));
        return results;
    }

    /// <summary>Prints the line of one utterance, with what is printed below it.</summary>
    private void Print(MeasuredResult result)
    {
        var utterance = result.Utterance;
        var verdict = result.Right ? "right" : "WRONG";
        var timing = result.Milliseconds is { } ms ? string.Create(CultureInfo.InvariantCulture, $"{ms:F0} ms") : "no answer";
        var checkedText = Checked(result);
        var failures = string.Concat(result.FailuresFound.Select(f => $", fails at \"{f.Failed}\", {f.Kind.Text()}"));
        var outOfWorld = result.OutOfWorld is { } word ? $", out of the world at \"{word}\"" : string.Empty;
        var opening = string.Join(" ", new[] { LlmAllowList.StateNote(utterance.NoteItems), LlmAllowList.Situation(utterance.Situation) }.OfType<string>());
        var noted = opening.Length > 0 ? $" (with \"{opening}\")" : string.Empty;
        var answeredBefore = result.AnswerBefore is { } before ? $", answered \"{before.ReplaceLineEndings(" ")}\"" : string.Empty;
        var after = result.EarlierSent.Count > 0 ? $" (after \"{string.Join("\", \"", result.EarlierSent)}\"{answeredBefore})"
            : utterance.FollowsUp ? " (a follow-up sent with no earlier words)"
            : string.Empty;
        var register = utterance.HasRegister && !result.WithinItsRegister && result.Sentences > 0
            ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences} sentences where its situation or note allows {utterance.MostSentences}")
            : string.Empty;
        var state = !utterance.Unrelated ? string.Empty
            : result.StateNamed is { } named ? $", names the state at \"{named}\""
            : result.Sentences > utterance.MostSentences ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences} sentences")
            : string.Empty;
        var noTool = utterance.NeedsNoTool && result.Sentences > utterance.NoToolSentences
            ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences} sentences")
            : string.Empty;
        var lists = result.Lists is { } list ? $", lists at \"{list}\"" : string.Empty;
        var recalls = result.Recalls is { } recall ? $", recalls at \"{recall}\"" : string.Empty;
        var labelled = result.Label is { } label ? $", opened with \"{label}\"" : string.Empty;
        var reasoned = result.ReasonedFound.Count > 0 ? ", held reasoning" : string.Empty;
        var askedNothing = utterance.AsksBack && result.Sentences > 0 && !result.AskedBack ? ", asks nothing back" : string.Empty;
        var afterQuery = result.AfterQuery is { } offered ? $", asks or offers after a query at \"{offered}\"" : string.Empty;
        var kindText = utterance.IsCommand ? "command" : utterance.NeedsNoTool ? "question needing no tool" : "question";
        var misses = result.Misses is { Count: > 0 } missed ? $", misses \"{string.Join("\", \"", missed)}\"" : string.Empty;
        output.WriteLine($"{kindText} {verdict}{checkedText}, {timing}, {Rounds(result.Rounds)}: \"{utterance.Words}\"{after}{noted} -> {string.Join("+", result.Got)}{failures}{outOfWorld}{state}{noTool}{register}{lists}{recalls}{labelled}{reasoned}{askedNothing}{afterQuery}{misses}");
        foreach (var run in result.QueriesRun)
        {
            var unguarded = StoreQueryTool.Unguarded(run.Sql) is { } seen ? $", {seen}" : string.Empty;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  query, {run.Took.TotalMilliseconds:F1} ms{(run.Refused is { } note ? $", refused: {note}" : string.Empty)}{unguarded}: {run.Sql.ReplaceLineEndings(" ")}"));
        }
        if (result.Milliseconds is null && result.Ending is { } ending)
        {
            output.WriteLine($"  {ending}");
        }

        foreach (var failure in result.FailuresFound)
        {
            output.WriteLine($"  fails: \"{failure.Sentence}\"");
        }

        if (result.OutOfWorldSentence is { } left)
        {
            output.WriteLine($"  out of the world: \"{left}\"");
        }

        if (result.StateSentence is { } stated)
        {
            output.WriteLine($"  names the state: \"{stated}\"");
        }

        if (result.ListSentence is { } listed)
        {
            output.WriteLine($"  lists: \"{listed}\"");
        }

        if (result.RecallSentence is { } recalled)
        {
            output.WriteLine($"  recalls: \"{recalled}\"");
        }

        if (result.AfterQuerySentence is { } offering)
        {
            output.WriteLine($"  asks or offers after a query: \"{offering}\"");
        }

        foreach (var note in result.NotesKept)
        {
            output.WriteLine($"  noted: \"{note}\"");
        }

        foreach (var held in result.ReasonedFound)
        {
            output.WriteLine($"  held back: \"{held.ReplaceLineEndings(" ")}\"");
        }

        if (result.Outside is { } outside)
        {
            output.WriteLine($"  outside the marker: \"{outside.ReplaceLineEndings(" ")}\"");
        }

        if (printAnswers && result.Answer is { Length: > 0 } answer)
        {
            output.WriteLine($"  said: \"{answer.ReplaceLineEndings(" ")}\"");
        }
    }

    /// <summary>
    /// What a line says of the number check: "failed the number check" only for an answer with a sentence that fails
    /// it, and "not answered whole" for one that began and then got no further; nothing otherwise. An answer with no
    /// sentence at all is said by the line's timing, "no answer".
    /// </summary>
    internal static string Checked(MeasuredResult result) =>
        result.Utterance.IsCommand || result.Checked || (result.FailuresFound.Count == 0 && result.Milliseconds is null) ? string.Empty
        : result.FailuresFound.Count > 0 ? ", failed the number check"
        : ", not answered whole";

    /// <summary>
    /// The rounds an exchange took, and, for the fourth, that it was sent with <c>tool_choice</c> <c>none</c>, so that a
    /// chain the bound cut shows as such.
    /// </summary>
    internal static string Rounds(int rounds) => rounds switch
    {
        1 => "1 round",
        Answers.MostRequests => string.Create(CultureInfo.InvariantCulture, $"{rounds} rounds, the last with tool_choice none"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{rounds} rounds"),
    };

    /// <summary>The summary line: the shares right and checked, and the median times.</summary>
    internal static string Summary(IReadOnlyList<MeasuredResult> results, LlmThinking thinking = LlmThinking.Off, string model = LlmModels.Exchange)
    {
        var commands = results.Where(r => r.Utterance.IsCommand).ToList();
        var questions = results.Where(r => !r.Utterance.IsCommand).ToList();
        var unrelated = results.Where(r => r.Utterance.Unrelated).ToList();
        var noTool = results.Where(r => r.Utterance.NeedsNoTool).ToList();
        var situated = results.Where(r => r.Utterance.HasRegister).ToList();
        var followUps = results.Where(r => r.Utterance.FollowsUp).ToList();
        var asking = results.Where(r => r.Utterance.AsksBack).ToList();
        var queried = questions.Where(r => r.QueriesRun.Count > 0 && r.Sentences > 0).ToList();
        var answeringBack = results.Where((r, i) => r.Utterance.FollowsUp && i > 0 && results[i - 1].Utterance.AsksBack).ToList();
        var thought = thinking == LlmThinking.AdaptiveLow ? "adaptive thinking at low effort" : "thinking off";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Model {model}, {thought}: commands right {Share(commands, r => r.Right)}, questions given the right queries {Share(questions, r => r.Right)}, answers passing the number check {Share(questions, r => r.Checked)}, answers in the world {Share(questions, r => r.OutOfWorld is null)}, unrelated answers leaving the state out {Share(unrelated, r => r.LeavesTheStateOut)}, answers with no list (a phrase in any answer, three commas where no tool is needed but about Mags) {Share(questions, r => r.Lists is null)}, answers recalling no earlier exchange, or after earlier words alone no earlier answer, {Share(questions, r => r.Recalls is null)}, follow-ups sent with the words before them {Share(followUps, r => r.EarlierSent.Count > 0)}, questions to ask back about asked back {Share(asking, r => r.AskedBack)}, their follow-ups sent with the question back {Share(answeringBack, r => r.AnswerBefore is not null)}, answers after a query asking and offering nothing {Share(queried, r => r.AfterQuery is null)}, answers the model opened with no speaker's label {Share(questions, r => r.Label is null)}, answers with a marker {Share(questions.Where(r => r.Marked is not null).ToList(), r => r.Marked is true)}, answers holding no reasoning the model wrote inside the marker, or anywhere with none, {Share(questions, r => r.ReasonedFound.Count == 0)}, questions needing no tool answered with none, in one sentence, up to three about Mags or up to eight for his story, {Share(noTool, r => r.ShortWithNoTool)}, answers within the sentences their situation or note allows {Share(situated, r => r.WithinItsRegister)}, lines keeping a note only where they ask for one {Share([.. results], r => r.NotesKept.Count > 0 == r.Utterance.Expected.Contains(LlmTools.KeepNote, StringComparer.Ordinal))}; median time to the actions {Median(commands)}, to the first sentence {Median(questions)}.");
    }

    /// <summary>
    /// The second summary line, of <c>query</c>'s measures: the answers right of the lines that say what they must
    /// hold, holding it and passing the number check; the queries refused; the queries with arithmetic on a number they
    /// wrote and with an average of rates, which the guards can't see (docs/crew-member-query.md); a query's median run time; the first
    /// request's median input tokens; and the median output tokens of a request that called a tool.
    /// </summary>
    internal static string Costs(IReadOnlyList<MeasuredResult> results)
    {
        var expecting = results.Where(r => !r.Utterance.IsCommand && r.Utterance.ExpectedWords.Count > 0).ToList();
        var queries = results.SelectMany(r => r.QueriesRun).ToList();
        var refused = queries.Where(q => q.Refused is not null).GroupBy(q => q.Refused!).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} \"{g.Key}\""));
        var refusals = queries.Any(q => q.Refused is not null) ? $" ({string.Join(", ", refused)})" : string.Empty;
        var unguarded = queries.Select(q => StoreQueryTool.Unguarded(q.Sql)).ToList();
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Questions answered right, holding what they must and passing the number check {Share(expecting, r => r.AnswersRight)}; queries refused {queries.Count(q => q.Refused is not null)} of {queries.Count}{refusals}; queries with {StoreQueryTool.ArithmeticOnItsNumbers} {unguarded.Count(u => u == StoreQueryTool.ArithmeticOnItsNumbers)}, with {StoreQueryTool.AverageOfRates} {unguarded.Count(u => u == StoreQueryTool.AverageOfRates)}; median run time of a query {MedianOf(queries.Select(q => q.Took.TotalMilliseconds), "F1")} ms; median input tokens of the first request {MedianOf(results.Where(r => r.FirstInputTokens > 0).Select(r => (double)r.FirstInputTokens), "F0")}; median output tokens of a request that called a tool {MedianOf(results.SelectMany(r => r.ToolCallOutputTokens ?? []).Select(t => (double)t), "F0")}.");
    }

    private static string MedianOf(IEnumerable<double> values, string format)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? "-" : sorted[sorted.Count / 2].ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The groups of <paramref name="expects"/> that no sentence of <paramref name="texts"/> holds, each met by any of its
    /// alternatives as whole words in any case.
    /// </summary>
    internal static List<string> Missing(IReadOnlyList<IReadOnlyList<string>> expects, IEnumerable<string> texts)
    {
        var spoken = string.Join(" ", texts);
        return [.. expects
            .Where(group => !group.Any(word => Regex.IsMatch(spoken, $@"(?<![\p{{L}}\p{{N}},.]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}]|[,.][0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            .Select(group => string.Join("/", group))];
    }

    /// <param name="followUps">The words held of the lines before: its chain's for a follow-up, none otherwise.</param>
    private async Task<MeasuredResult> RunOneAsync(MeasuredUtterance utterance, ExchangeBudget budget, FollowUps followUps, CancellationToken cancellation)
    {
        var (earlier, answerBefore, _) = followUps.Held();
        var world = new MadeUpWorld(new StateNow(utterance.NoteItems, utterance.Situation, MadeUpWorld.Session));
        var queries = new List<StoreQueryRun>();
        using var store = new MadeUpStore(time, run => queries.Add(run));
        var notes = new MadeUpNotes();
        var counting = new CountingClient(client);
        var carried = new List<string>();
        var named = new List<string>();
        var said = new List<Saying>();
        var started = Stopwatch.GetTimestamp();
        double? first = null;
        var today = LocalCalendar.LocalDate(time.GetUtcNow(), time.LocalTimeZone);

        // The exchange's log is not kept: what the line needs, AskAsync returns.
        using var log = ConsoleSession.Log(TextWriter.Null, time);
        var answers = new Answers(
            new LlmSender(counting, keys, time, log),
            world,
            budget,
            saying =>
            {
                lock (said)
                {
                    said.Add(saying);
                    if (saying is TextSaying)
                    {
                        first ??= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    }
                }
            },
            (phrases, _) =>
            {
                first ??= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                carried.AddRange(phrases.Select(p => p.Name));
            },
            time,
            log,
            thinking,
            store.Tool,
            sent => named.AddRange(sent),
            followUps: followUps,
            model: model,
            notes: notes);
        var exchange = await answers.AskAsync(utterance.Words, cancellation).ConfigureAwait(false);
        var ending = exchange.Text;
        var rounds = exchange.Requests;

        List<Saying> heard;
        lock (said)
        {
            heard = [.. said];
        }

        var responses = counting.Responses;
        var firstInput = responses.Count > 0 ? responses[0].InputTokens + responses[0].CacheReadTokens + responses[0].CacheWriteTokens : 0;
        var callOutputs = responses.Where(r => r.StopReason == "tool_use").Select(r => r.OutputTokens).ToList();
        if (utterance.IsCommand)
        {
            // A note kept beside a command is still wrong: the command's line wants its actions and nothing else.
            return new MeasuredResult(utterance, carried.SequenceEqual(utterance.Expected, StringComparer.Ordinal) && notes.Kept.Count == 0, true, carried, first, ending, rounds, FirstInputTokens: firstInput, ToolCallOutputTokens: callOutputs, Earlier: earlier, AnswerBefore: answerBefore, Noted: notes.Kept);
        }

        // A query the guards refused answered nothing, so it doesn't count as the line's query; a note is counted only
        // when it was kept.
        var built = responses.Any(r => r.ToolsCalled.Contains(LlmTools.ShipBuild, StringComparer.Ordinal));
        IReadOnlyList<string> tools =
        [
            .. queries.Any(q => q.Refused is null) ? [LlmTools.Query] : Array.Empty<string>(),
            .. built ? [LlmTools.ShipBuild] : Array.Empty<string>(),
            .. notes.Kept.Count > 0 ? [LlmTools.KeepNote] : Array.Empty<string>(),
        ];
        // A question is right with exactly its line's tools, so that ship_build beside a query, which may name a part, is wrong.
        var right = tools.Order(StringComparer.Ordinal).SequenceEqual(utterance.Expected.Distinct().Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var answered = heard.Any(s => s is TextSaying);
        var cut = heard.Any(s => s is LineSaying { Name: FixedLines.NoAnswer });
        var texts = heard.Select(s => s.Value).OfType<TextSaying>().ToList();

        // The whole answer is checked once it is spoken, against what every query the store ran gave (docs/voice-llm-checking.md "Checking the Answer"), with
        // the names the exchange's names' line sent taken out as a result's are (#521), and so are the line's own allowed words (#661).
        var failures = Failures(utterance, named, queries, today, texts.Select(t => t.Text));
        var outOfWorld = texts.Select(s => (Word: OutOfWorld(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null);
        var state = utterance.Unrelated ? texts.Select(s => (Word: NamesTheState(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null) : default;
        var lists = texts.Select(s => (Word: ListsAt(s.Text, utterance.ListsByCommas), s.Text)).FirstOrDefault(s => s.Word is not null);
        // With earlier words sent, only a reference back to what Mags answered is counted, since one to what the player
        // asked may be right, and with his last answer sent too, none is (DATA-31, docs/crew-member-speech.md "Memory").
        var recalls = texts.Select(s => (Word: answerBefore is not null ? null : earlier.Count > 0 ? RecallsAnAnswer(s.Text) : Recalls(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null);
        // An answer after a query is not carried, so a question or an offer in it would leave the player's reply without
        // it (docs/crew-member-speech.md "Memory").
        var afterQuery = queries.Count > 0 ? texts.Select(s => (Word: AsksOrOffers(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null) : default;

        // The label is read from the answering response, the last, as the model wrote it, since the app takes it off
        // before it is spoken (SpeakerLabel). With no answer spoken, the last response may be a round's whose text was
        // dropped, so none is read.
        // The reasoning is read the same way, as the app reads the answer (Reasoning.At), with the label after it, but
        // from the last response whenever it called no tool, answered or not, since an answer that was all reasoning
        // speaks nothing and ends with the "no answer" clip.
        // Both are read in what the markers held, as the app speaks only that, or in the whole text with none (SayMarks), so
        // that reasoning counted is reasoning inside a marker.
        var marked = responses.Count > 0 && responses[^1].StopReason != "tool_use" ? SayMarks.Read(responses[^1].Text()) : null;
        var opening = marked is null ? null : Reasoning.At(marked);
        var label = answered ? opening?.Label : null;
        var reasoned = opening?.Held ?? [];
        return new MeasuredResult(
            utterance, right, answered && !cut && failures.Count == 0, tools, first, ending, rounds, failures, outOfWorld.Word, outOfWorld.Word is null ? null : outOfWorld.Text,
            state.Word, state.Word is null ? null : state.Text, texts.Count,
            lists.Word, lists.Word is null ? null : lists.Text, recalls.Word, recalls.Word is null ? null : recalls.Text,
            utterance.Expects is null ? null : Missing(utterance.ExpectedWords, texts.Select(t => t.Text)), queries, firstInput, callOutputs, string.Join(" ", texts.Select(t => t.Text)), label, reasoned, earlier, answerBefore, afterQuery.Word, afterQuery.Word is null ? null : afterQuery.Text, notes.Kept, marked?.Marked, marked is { HeldOutside: true } ? marked.Outside : null);
    }

    /// <summary>
    /// The sentences of an answer that fail the number check, run once on the whole answer as the app runs it, against
    /// what every query gave, with the names the names' line sent and the line's allowed words taken as held.
    /// </summary>
    internal static IReadOnlyList<CheckCut> Failures(MeasuredUtterance utterance, IEnumerable<string> named, IEnumerable<StoreQueryRun> queries, DateOnly today, IEnumerable<string> sentences)
    {
        var check = new AnswerCheck(today);
        check.Named(named.Concat(utterance.AllowedWords));
        foreach (var run in queries)
        {
            check.Ran(run);
        }

        return check.Failures(sentences);
    }

    /// <summary>The client, keeping each response for its token counts and its text.</summary>
    internal sealed class CountingClient(ILlmClient inner) : ILlmClient
    {
        private readonly List<LlmResponse> _responses = [];

        public IReadOnlyList<LlmResponse> Responses
        {
            get
            {
                lock (_responses)
                {
                    return [.. _responses];
                }
            }
        }

        public async Task<LlmResponse> SendAsync(LlmRequest request, string key, Action<string>? text, CancellationToken cancellation)
        {
            var response = await inner.SendAsync(request, key, text, cancellation).ConfigureAwait(false);
            lock (_responses)
            {
                _responses.Add(response);
            }

            return response;
        }
    }

    /// <summary>
    /// The phrases of an answer that lists what Mags can do (docs/crew-member-speech.md "Never Listing What It Can Do"):
    /// "i can tell you about" in its listing form, so that "All I can tell you" is no list (#661). An offer ("want me
    /// to…?") or a question back is no list, since his last answer reaches the next exchange (DATA-31).
    /// </summary>
    internal static IReadOnlyList<string> ListWords { get; } =
        ["i can help", "i can answer", "i can tell you about", "you can ask", "just ask me", "ask me about"];

    /// <summary>
    /// The phrases of an offer (docs/crew-member-speech.md "Memory"), counted in an answer after a query, where an offer
    /// is not carried to the next exchange.
    /// </summary>
    internal static IReadOnlyList<string> OfferWords { get; } =
        ["would you like", "want me to", "shall i", "let me know if", "let me know when", "if you tell me", "if you want"];

    /// <summary>What <see cref="AsksOrOffers"/> gives for a sentence that asks a question.</summary>
    internal const string QuestionMark = "?";

    /// <summary>
    /// What makes the sentence ask or offer: <see cref="QuestionMark"/> for one with a question mark, or the first of
    /// <see cref="OfferWords"/> in it, as whole words and in any case; null when neither.
    /// </summary>
    internal static string? AsksOrOffers(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return sentence.Contains('?', StringComparison.Ordinal) ? QuestionMark : FirstWord(OfferWords, sentence);
    }

    /// <summary>
    /// What <see cref="ListsAt"/> gives for a sentence with "ask me" and a later "and i'll", an offer of what Mags will do
    /// when asked ("Ask me the figures and I'll pull them from the records", #661). "Don't ask me" and "you ask me" before
    /// it offer nothing ("You ask me that again and I'll…"), so they don't count.
    /// </summary>
    internal const string AskMeAndIll = "ask me ... and i'll";

    // "ask me" with a later "and i'll", as whole words, with a straight apostrophe, not after "don't", "never" or "you".
    [GeneratedRegex(@"(?<!\b(?:don't|never|you)\s+)\bask me\b.*\band i'll\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AskMeThenIll();

    /// <summary>
    /// The commas in one sentence from which it counts as a list, in an answer to a question needing no tool but one
    /// about Mags himself.
    /// </summary>
    internal const int ListCommas = 3;

    /// <summary>
    /// What makes the sentence a list: the first of <see cref="ListWords"/> in it, as whole words and in any case, or
    /// <see cref="AskMeAndIll"/> for "ask me" with a later "and i'll", or, when <paramref name="byCommas"/>, "three commas" for one with <see cref="ListCommas"/> or more, not counting a
    /// comma that groups a figure's digits (41,000); null when neither. The commas count only in an answer to a question
    /// needing no tool, where a list of what Mags can do shows up, since an answer from a tool may rightly string its
    /// facts in clauses, and not in one about Mags himself, which names the kinds of thing he does
    /// (<see cref="MeasuredUtterance.ListsByCommas"/>).
    /// </summary>
    internal static string? ListsAt(string sentence, bool byCommas)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return FirstWord(ListWords, sentence)
            ?? (AskMeThenIll().IsMatch(Straight(sentence)) ? AskMeAndIll : null)
            ?? (byCommas && Regex.Count(sentence, @"(?<!\d),|,(?!\d)") >= ListCommas ? "three commas" : null);
    }

    /// <summary>
    /// The phrases of an answer that refers back to an earlier exchange, counted where no earlier words were sent, since
    /// nothing of one is then kept (docs/crew-member-speech.md "Memory", DATA-31).
    /// </summary>
    internal static IReadOnlyList<string> RecallWords { get; } =
        ["you said earlier", "you said before", "earlier you said", "you asked before", "you asked earlier", "earlier you asked", "as we discussed", "last time you asked", "last time you said", "last time you mentioned", "last time you told me", "last time we spoke", "last time we talked", "like i said", "as i said"];

    /// <summary>
    /// The phrases of an answer that refers back to what Mags answered, counted where earlier words were sent, since
    /// only the player's words are (DATA-31).
    /// </summary>
    internal static IReadOnlyList<string> AnswerRecallWords { get; } = ["like i said", "as i said", "as we discussed"];

    /// <summary>The first of <see cref="RecallWords"/> in the sentence, as whole words and in any case, or null.</summary>
    internal static string? Recalls(string sentence) => FirstWord(RecallWords, sentence);

    /// <summary>The first of <see cref="AnswerRecallWords"/> in the sentence, as whole words and in any case, or null.</summary>
    internal static string? RecallsAnAnswer(string sentence) => FirstWord(AnswerRecallWords, sentence);

    /// <summary>
    /// The words that name the player's or the ship's state as the state note gives it, so that an answer to a question
    /// the note does not bear on is seen to name it (docs/voice-llm-briefing.md "The State Note").
    /// </summary>
    internal static IReadOnlyList<string> StateWords { get; } =
        ["health", "oxygen", "temperature", "heart", "pulse", "hull", "shield", "shields", "warning", "warnings", "food", "hungry", "drink", "thirsty", "suit"];

    /// <summary>The first of <see cref="StateWords"/> in the text, as a whole word and in any case, or null.</summary>
    internal static string? NamesTheState(string text) => FirstWord(StateWords, text);

    /// <summary>
    /// The words an answer in the crew member's voice never says, since each names what is outside the world: the game,
    /// the app, a patch, or the model (docs/voice-llm.md "The Crew Member").
    /// </summary>
    internal static IReadOnlyList<string> OutOfWorldWords { get; } =
        ["star citizen", "game", "games", "app", "apps", "application", "patch", "patches", "ai", "language model", "tool", "tools"];

    /// <summary>The first of <see cref="OutOfWorldWords"/> in the text, as a whole word and in any case, or null.</summary>
    internal static string? OutOfWorld(string text) => FirstWord(OutOfWorldWords, text);

    /// <summary>
    /// The first of the words in the text, as whole words and in any case, with a typographic apostrophe read as a
    /// straight one, so that "I’ll go through" is found as "i'll go through".
    /// </summary>
    internal static string? FirstWord(IReadOnlyList<string> words, string text)
    {
        var straight = Straight(text);
        return words.FirstOrDefault(word => Regex.IsMatch(straight, $@"\b{Regex.Escape(word)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    /// <summary>The text with a typographic apostrophe read as a straight one.</summary>
    private static string Straight(string text) => text.Replace('’', '\'').Replace('‘', '\'');

    private static string Share(List<MeasuredResult> results, Func<MeasuredResult, bool> counts) =>
        results.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{results.Count(counts)} of {results.Count}");

    private static string Median(List<MeasuredResult> results)
    {
        var times = results.Select(r => r.Milliseconds).OfType<double>().Order().ToList();
        return times.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 2]:F0} ms");
    }
}

/// <summary>
/// Mags's notes for one line of the measuring: <see cref="MadeUpWorld.Notes"/> to start with, and each note
/// <c>keep_note</c> keeps held in memory alone, kept for the line's printout and dropped with it.
/// </summary>
internal sealed class MadeUpNotes : IMagsNotes
{
    private readonly List<string> _notes = [.. MadeUpWorld.Notes];
    private readonly List<string> _kept = [];

    /// <summary>The notes <c>keep_note</c> kept in the line, in order.</summary>
    public IReadOnlyList<string> Kept
    {
        get
        {
            lock (_notes)
            {
                return [.. _kept];
            }
        }
    }

    public IReadOnlyList<string> Read()
    {
        lock (_notes)
        {
            return [.. _notes];
        }
    }

    public NoteOutcome Keep(string note, int? replaces)
    {
        lock (_notes)
        {
            if (replaces is { } index)
            {
                if (index >= _notes.Count)
                {
                    return NoteOutcome.NoSuchNote;
                }

                _notes[index] = note;
                _kept.Add(note);
                return NoteOutcome.Replaced;
            }

            if (_notes.Count >= NoteRules.MostNotes)
            {
                return NoteOutcome.Full;
            }

            _notes.Add(note);
            _kept.Add(note);
            return NoteOutcome.Kept;
        }
    }
}

/// <summary>
/// The made-up world of the measuring, whose figures and positions are fixed and invented, so that no player's data
/// reaches the API while the questions are measured: the state note and the situation the set's line gives, the
/// invented player and ship, and a few places, which the made-up store (<see cref="MadeUpStore"/>) holds in its views.
/// </summary>
/// <param name="state">The made-up state note's items and situation, as the set's line gives them; none when null.</param>
internal sealed class MadeUpWorld(StateNow? state = null) : IGameReadings
{
    /// <summary>The made-up note and situation the set's line gives, read as the app reads its own.</summary>
    public Task<StateNow> StateNoteAsync(CancellationToken cancellation) => Task.FromResult(state ?? StateNow.None);

    /// <summary>
    /// The made-up session, as the app would read it from the made-up store's history (docs/voice-llm-briefing.md "This
    /// Session"): today's last run, a contract in the Cutlass, closed in profit; the last stop, Everus
    /// Harbor, where today's last leg arrived and the player is, so that the briefing leaves it out as the app would; and
    /// the Cutlass lost in combat. No death, so that the situation each line gives stays its own.
    /// </summary>
    internal static SessionEvents Session { get; } = new(
        new SessionRun(SessionActivity.Contract, GameName.Of("Cutlass Black"), SessionOutcome.Profit),
        GameName.Of("Everus Harbor"),
        new SessionLoss(GameName.Of("Cutlass Black"), SessionLossReason.Combat),
        Died: false);

    /// <summary>
    /// Mags's made-up notes on the player, which every line's briefing carries (docs/voice-llm-briefing.md "Mags's
    /// Notes"): a dislike and a piece of their history, neither a figure, so that the run shows whether they pull an
    /// answer or a command off course.
    /// </summary>
    internal static IReadOnlyList<string> Notes { get; } =
    [
        "Can't stand hauling cargo; would sooner fly bounties.",
        "Lost a Cutlass to pirates near Yela once, and still won't fly past it.",
    ];

    /// <summary>
    /// The invented player, unrounded, which the made-up store's <c>player_now</c> reads: one field low, one unknown, the
    /// crime stat as on 4.10, and the rest with no band yet, so that the run shows each said as designed
    /// (docs/voice-llm-readings.md "The Measure").
    /// </summary>
    internal static PlayerNow Player { get; } = new(0.82, 0.64, 0.18, 0.55, 36.9, 78, "no", -41, CrimeStat: null);

    /// <summary>
    /// The invented ship in flight, unrounded, which the made-up store's <c>ship_now</c> reads: a Cutlass with the
    /// shields' warning lit at major and the coolers' at minor, the quantum fuel unknown as on 4.10 and the hull and
    /// shields unknown as before 5.0, so that the run shows each said as designed.
    /// </summary>
    internal static ShipNow Ship { get; } = new(
        "DRAK_Cutlass_Black", Power: "on", ShieldPower: "on", Gear: "up", Vtol: "off", Landed: false,
        [.. GameSignals.WarningKeys.Select(key => KeyValuePair.Create(key, (string?)(key switch { "shld" => "major", "cool" => "minor", _ => "nominal" })))],
        Hydrogen: 0.4, Quantum: null, Decoys: 12, Noise: 4);

    /// <summary>The entity name of the made-up stop the player is at.</summary>
    private const string Stop = "MadeUp_Everus_Harbor";

    /// <summary>A made-up store of a few places, with invented positions and services, which the made-up crew member's store (<see cref="MadeUpStore"/>) holds too.</summary>
    internal static PlaceStore MadeUpPlaces()
    {
        static Place P(string key, string name, PlaceKind kind, string? parent, Position position, string[]? services = null, string[]? entities = null) =>
            new(key, name, kind, parent, true, position, services ?? [], entities ?? []);

        return new PlaceStore("LIVE", "made-up", "0.0.0.0", "0", DateTimeOffset.UnixEpoch,
        [
            P("Stanton", "Stanton", PlaceKind.System, null, new(0, 0, 0)),
            P("StantonStar", "Stanton", PlaceKind.Star, "Stanton", new(0, 0, 0)),
            P("Hurston", "Hurston", PlaceKind.Planet, "StantonStar", new(1.2e10, 0, 0)),
            P("Lorville", "Lorville", PlaceKind.City, "Hurston", new(1.2e10, 1e6, 0), [Services.VehicleServices, Services.Medical, Services.Armour, Services.Weapons, Services.Food, Services.Hangar]) with
            {
                Description = "A made-up city of grey towers under a hazy sky, around a company's factories. It was built 120 years ago.",
            },
            P("EverusHarbor", "Everus Harbor", PlaceKind.Station, "Hurston", new(1.2e10, 0, 1.4e6), [Services.Docking, Services.Refinery, Services.Food], [Stop]) with
            {
                Description = "A made-up station in orbit of Hurston, busy with haulers and miners bringing ore to its refinery.",
            },
            P("Arial", "Arial", PlaceKind.Moon, "Hurston", new(1.2e10 + 4e8, 0, 0)),
            P("MillersRest", "Miller's Rest", PlaceKind.Outpost, "Arial", new(1.2e10 + 4e8, 3e5, 0), [Services.LandingPad, Services.VehicleServices]),
            P("GreenGlade", "Green Glade Station", PlaceKind.Station, "StantonStar", new(1.1e10, 0, 0), [Services.VehicleServices, Services.Medical, Services.Armour, Services.Refinery]),
            P("Crusader", "Crusader", PlaceKind.Planet, "StantonStar", new(-2e10, 0, 0)),
            P("Orison", "Orison", PlaceKind.City, "Crusader", new(-2e10, 1e6, 0), [Services.VehicleServices, Services.Medical, Services.Clothing]),
        ]);
    }
}
