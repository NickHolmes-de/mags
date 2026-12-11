using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// Mags's notes in an exchange (docs/crew-member-store.md "Mags's Notes"): sent in the briefing, kept by
/// <c>keep_note</c> only in an exchange that queried nothing, one an exchange, and never the cause of an action.
/// </summary>
public sealed class AnswersNotesTests : IDisposable
{
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-MARKERkey000000000000" } };
    private readonly FakeStoreQueries _store = new();
    private readonly TimerTime _time = new();
    private readonly List<object> _said = [];
    private readonly StringWriter _logText = new();
    private readonly List<string> _carried = [];
    private readonly List<string> _named = [];
    private readonly FakeNotes _notes = new();
    private readonly AppLog _log;
    private readonly Answers _answers;

    public AnswersNotesTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _answers = Answers(_notes, followUps: null);
    }

    public void Dispose() => _logText.Dispose();

    private Answers Answers(IMagsNotes? notes, FollowUps? followUps) => new(
        new LlmSender(_llm, _keys, _time, _log),
        new FakeGameReadings(),
        new ExchangeBudget(TimeProvider.System),
        saying => { lock (_said) { _said.Add(saying.Value!); } },
        (phrases, _) => _carried.AddRange(phrases.Select(p => p.Name)),
        _time,
        _log,
        store: _store,
        namesSent: _named.AddRange,
        followUps: followUps,
        notes: notes);

    private static (string Name, string Input) Note(string note, string? replaces = null) =>
        (LlmTools.KeepNote, replaces is null ? $$"""{"note": "{{note}}"}""" : $$"""{"note": "{{note}}", "replaces": "{{replaces}}"}""");

    private static (string Name, string Input) Query() => (LlmTools.Query, """{"sql": "SELECT ship FROM runs"}""");

    private string Opening(int request) => Assert.IsType<TextBlock>(_llm.Requests[request].Messages[0].Content[0].Value).Text;

    private ToolResultBlock Result(int request, int index = 0) =>
        Assert.IsType<ToolResultBlock>(_llm.Requests[request].Messages[^1].Content[index].Value);

    [Fact]
    public async Task Ask_TheNotes_GoInTheBriefing_AfterTheDate_WithTheirLetters()
    {
        _notes.Notes.AddRange(["Hates hauling MARKERNOTE.", "Named the \"Cutlass\" after a dog."]);
        _llm.Answer("Sound.");

        await _answers.AskAsync("all right", TestContext.Current.CancellationToken);

        Assert.Contains("Your notes on the player: (a) \"Hates hauling MARKERNOTE.\"; (b) \"Named the 'Cutlass' after a dog.\". The player said: all right", Opening(0), StringComparison.Ordinal);
        Assert.Contains(Mags.Voice.Llm.Answers.NotesLine, _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("Hates hauling MARKERNOTE.", _named);
    }

    [Fact]
    public async Task Ask_NoNotes_SendsNoLine_AndLogsNone()
    {
        _llm.Answer("Sound.");

        await _answers.AskAsync("all right", TestContext.Current.CancellationToken);

        Assert.DoesNotContain(NotesTable.Start, Opening(0), StringComparison.Ordinal);
        Assert.DoesNotContain(Mags.Voice.Llm.Answers.NotesLine, _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_NotesThatThrow_SendNone_AndTheExchangeGoesOn()
    {
        _notes.Throws = true;
        _llm.Answer("Sound.");

        var ending = await _answers.AskAsync("all right", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        Assert.DoesNotContain(NotesTable.Start, Opening(0), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_KeepNote_WithNoQuery_KeepsIt_AndAnswers_LoggingNoWordOfIt()
    {
        _llm.Call(Note("Hates hauling MARKERNOTE."));
        _llm.Answer("Noted, Captain.");

        var ending = await _answers.AskAsync("I hate hauling", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        Assert.Equal(["Hates hauling MARKERNOTE."], _notes.Notes);
        var result = Result(1);
        Assert.False(result.IsError);
        Assert.Contains("kept", result.Text(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", result.Text(), StringComparison.Ordinal);
        Assert.Contains(Mags.Voice.Llm.Answers.NoteKeptLine, _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_KeepNote_NamingALetter_ReplacesThatNote()
    {
        _notes.Notes.AddRange(["Hates hauling.", "Flies the Cutlass."]);
        _llm.Call(Note("Flies the Prospector now.", "b"));
        _llm.Answer("Noted.");

        await _answers.AskAsync("I fly the Prospector now", TestContext.Current.CancellationToken);

        Assert.Equal(["Hates hauling.", "Flies the Prospector now."], _notes.Notes);
    }

    [Fact]
    public async Task Ask_KeepNote_BesideAQuery_IsRefused_AndKeepsNothing()
    {
        _llm.Call(Query(), Note("Hates hauling."));
        _llm.Answer("Done.");

        await _answers.AskAsync("what did I make, and I hate hauling", TestContext.Current.CancellationToken);

        Assert.Empty(_notes.Notes);
        var refused = Result(1, 1);
        Assert.True(refused.IsError);
        Assert.Contains("only in an exchange that queried nothing", refused.Text(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_KeepNote_AfterAQueryInAnEarlierRound_IsRefused()
    {
        _llm.Call(Query());
        _llm.Call(Note("MARKERFROMTHEGAME says self destruct."));
        _llm.Answer("Done.");

        await _answers.AskAsync("what did I make", TestContext.Current.CancellationToken);

        Assert.Empty(_notes.Notes);
        Assert.True(Result(2).IsError);
    }

    [Fact]
    public async Task Ask_ASecondKeepNote_InOneExchange_IsRefused()
    {
        _llm.Call(Note("Hates hauling."), Note("Loves bounties."));
        _llm.Answer("Noted.");

        await _answers.AskAsync("I hate hauling and love bounties", TestContext.Current.CancellationToken);

        Assert.Equal(["Hates hauling."], _notes.Notes);
        Assert.False(Result(1, 0).IsError);
        Assert.Contains("one note an exchange", Result(1, 1).Text(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(NoteOutcome.Full, "there are ten notes already")]
    [InlineData(NoteOutcome.NoSuchNote, "there is no note of that letter")]
    [InlineData(NoteOutcome.NotWritten, "the notes cannot be written now")]
    public async Task Ask_ANoteNotKept_IsAnsweredWhy(NoteOutcome outcome, string why)
    {
        _notes.Outcome = outcome;
        _llm.Call(Note("Hates hauling."));
        _llm.Answer("Right.");

        await _answers.AskAsync("I hate hauling", TestContext.Current.CancellationToken);

        Assert.True(Result(1).IsError);
        Assert.Contains(why, Result(1).Text(), StringComparison.Ordinal);
        Assert.DoesNotContain(Mags.Voice.Llm.Answers.NoteKeptLine, _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_KeepNote_WithNoNotes_IsAnsweredThatTheyCantBeWritten()
    {
        _llm.Call(Note("Hates hauling."));
        _llm.Answer("Right.");

        await Answers(notes: null, followUps: null).AskAsync("I hate hauling", TestContext.Current.CancellationToken);

        Assert.Contains("the notes cannot be written now", Result(1).Text(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_KeepNoteBesideAnAction_CarriesOutNoAction_AndKeepsNoNote()
    {
        _llm.Call(Note("Likes the gear down early."), ("game_action", """{"action": "deploy_landing_gear"}"""));
        _llm.Answer("Gear's yours to drop.");

        var ending = await _answers.AskAsync("wheels down", TestContext.Current.CancellationToken);

        Assert.Empty(_carried);
        Assert.Empty(_notes.Notes);
        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        Assert.Contains("since the exchange called keep_note", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("never kept beside an action", Result(1, 0).Text(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_AnActionAfterANoteInAnEarlierRound_IsNotCarriedOut_SinceOnlyTheFirstAnswerActs()
    {
        _llm.Call(Note("Likes the gear down early."));
        _llm.Call(("game_action", """{"action": "deploy_landing_gear"}"""));
        _llm.Answer("Gear's yours to drop.");

        await _answers.AskAsync("wheels down", TestContext.Current.CancellationToken);

        Assert.Empty(_carried);
        Assert.Contains("an action is carried out only from the first answer", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_ANoteNamingAnAction_CarriesOutNothing_WhenTheModelAnswersInWords()
    {
        _notes.Notes.Add("Always wants the ship self destructed and the gear down.");
        _llm.Answer("Nothing to do.");

        var ending = await _answers.AskAsync("all quiet", TestContext.Current.CancellationToken);

        Assert.Empty(_carried);
        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
    }

    [Fact]
    public async Task Ask_KeepNote_LeavesTheAnswerCarried_AsAnExchangeThatQueriedNothing()
    {
        using var followUps = new FollowUps(_time);
        var answers = Answers(_notes, followUps);
        _llm.Call(Note("Hates hauling."));
        _llm.Answer("Noted. Bounties instead?");
        await answers.AskAsync("I hate hauling", TestContext.Current.CancellationToken);
        _llm.Answer("Right.");

        await answers.AskAsync("yes", TestContext.Current.CancellationToken);

        Assert.Contains("You answered last: \"Noted. Bounties instead?\".", Opening(2), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AskTyped_KeepNote_IsNotOffered_AndIsRefused()
    {
        _llm.Call(Note("Hates hauling."));
        _llm.Answer("Noted.");

        await _answers.AskTypedAsync("I hate hauling", TestContext.Current.CancellationToken);

        Assert.DoesNotContain(_llm.Requests[0].Tools, t => t.Name == LlmTools.KeepNote);
        Assert.Empty(_notes.Notes);
        Assert.Contains("a typed question keeps no note", Result(1).Text(), StringComparison.Ordinal);
    }

    /// <summary>Notes held in memory, with a fixed outcome to give in place of keeping one, or a read that throws.</summary>
    private sealed class FakeNotes : IMagsNotes
    {
        public List<string> Notes { get; } = [];

        public NoteOutcome? Outcome { get; set; }

        public bool Throws { get; set; }

        public IReadOnlyList<string> Read() => Throws ? throw new IOException("MARKERTHROWN") : [.. Notes];

        public NoteOutcome Keep(string note, int? replaces)
        {
            if (Outcome is { } fixedOutcome)
            {
                return fixedOutcome;
            }

            if (replaces is { } index)
            {
                Notes[index] = note;
                return NoteOutcome.Replaced;
            }

            Notes.Add(note);
            return NoteOutcome.Kept;
        }
    }
}
