using System.Text.Json;
using Mags.Logging;
using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

/// <summary>The transcript's line of an exchange, from <c>Answers</c> through <c>TranscriptFile</c> (DATA-30).</summary>
public sealed class TranscriptTests : IDisposable
{
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-MARKERkey000000000000" } };
    private readonly FakeStoreQueries _store = new();
    private readonly TimerTime _time = new();
    private readonly List<object> _said = [];
    private readonly List<TranscriptLine> _lines = [];
    private readonly StringWriter _logText = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("mags-transcript-").FullName;
    private readonly AppLog _log;

    public TranscriptTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private string FilePath => Path.Combine(_folder, TranscriptFile.Name);

    private Answers AnswersWith(Action<TranscriptLine>? transcribe) =>
        new(
            new LlmSender(_llm, _keys, _time, _log),
            new FakeGameReadings(),
            new ExchangeBudget(TimeProvider.System),
            saying => _said.Add(saying.Value!),
            (_, _) => { },
            _time,
            _log,
            store: _store,
            transcribe: transcribe);

    [Fact]
    public async Task Ask_AQueryARefusalAndAnAnswer_AreWrittenAsTheExchangesLine()
    {
        _llm.Call(
            (LlmTools.Query, """{"sql": "SELECT activity, sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' GROUP BY activity"}"""),
            (LlmTools.Query, """{"sql": "SELECT ship FROM runs", "limit": 3}"""));
        _llm.Answer("Mining made 41,000 aUEC. That's this month.");
        var file = new TranscriptFile(FilePath, _log);

        var ending = await AnswersWith(file.Append).AskAsync("what did mining make", TestContext.Current.CancellationToken);

        var text = File.ReadAllText(FilePath);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.Single(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("activity = 'mining'", text, StringComparison.Ordinal);
        using var line = JsonDocument.Parse(text);
        var root = line.RootElement;
        Assert.Equal("spoken", root.GetProperty("source").GetString());
        Assert.Equal("what did mining make", root.GetProperty("words").GetString());
        Assert.Equal(LlmModels.Exchange, root.GetProperty("model").GetString());
        Assert.Equal(ending.Text, root.GetProperty("ending").GetString());
        Assert.Equal(["Mining made 41,000 aUEC.", "That's this month."], root.GetProperty("answer").EnumerateArray().Select(s => s.GetString()));
        Assert.Empty(root.GetProperty("clips").EnumerateArray());
        Assert.True(root.GetProperty("started").GetDateTimeOffset() <= root.GetProperty("ended").GetDateTimeOffset());

        var requests = root.GetProperty("requests").EnumerateArray().ToList();
        Assert.Equal(2, requests.Count);
        Assert.All(requests, r =>
        {
            Assert.Equal(100, r.GetProperty("input_tokens").GetInt32());
            Assert.Equal(20, r.GetProperty("output_tokens").GetInt32());
            Assert.True(r.TryGetProperty("milliseconds", out _));
        });
        Assert.Equal("tool_use", requests[0].GetProperty("stop_reason").GetString());

        // The opening, the calls with their input, the results with the refusal marked, and the answer.
        var messages = root.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(["user", "assistant", "user", "assistant"], messages.Select(m => m.GetProperty("role").GetString()));
        Assert.Contains("The player said: what did mining make", Content(messages[0])[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        var calls = Content(messages[1]);
        Assert.Equal(["tool_use", "tool_use"], calls.Select(c => c.GetProperty("type").GetString()));
        Assert.Contains("activity = 'mining'", calls[0].GetProperty("input").GetProperty("sql").GetString(), StringComparison.Ordinal);
        var results = Content(messages[2]);
        Assert.Equal(["tool_result", "tool_result"], results.Select(r => r.GetProperty("type").GetString()));
        Assert.False(results[0].TryGetProperty("is_error", out _));
        Assert.Contains("41,000", results[0].GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.True(results[1].GetProperty("is_error").GetBoolean());
        Assert.Equal("Mining made 41,000 aUEC. That's this month.", Content(messages[3])[0].GetProperty("text").GetString());
        Assert.DoesNotContain(Answers.SystemPrompt, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_MarkersInTheWordsTheQueryTheResultAndTheAnswer_ReachTheTranscriptAndNoLog()
    {
        (_store.Columns, _store.Rows, _store.Names) = (["faction", "profit_auec"], [["MARKERFACTION", "41,000"]], ["MARKERFACTION"]);
        _llm.Call((LlmTools.Query, """{"sql": "SELECT faction, sum(profit_auec) AS profit_auec FROM runs WHERE faction = 'MARKERSQL' GROUP BY faction"}"""));
        _llm.Answer("MARKERFACTION paid 41,000 aUEC, MARKERANSWER.");
        var file = new TranscriptFile(FilePath, _log);

        await AnswersWith(file.Append).AskAsync("what did MARKERQUESTION pay", TestContext.Current.CancellationToken);
        await AnswersWith(file.Append).AskTypedAsync("what did MARKERTYPED pay", TestContext.Current.CancellationToken);

        var text = File.ReadAllText(FilePath);
        foreach (var marker in new[] { "MARKERQUESTION", "MARKERTYPED", "MARKERSQL", "MARKERFACTION", "MARKERANSWER" })
        {
            Assert.Contains(marker, text, StringComparison.Ordinal);
        }

        Assert.Equal(2, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Append_AFileThatCantBeWritten_LogsTheTypeAlone_AndThrowsNothing()
    {
        // The path is a folder, which can't be opened as a file.
        var file = new TranscriptFile(_folder, _log);

        file.Append(Line("MARKERWORDS"));

        var log = _logText.ToString();
        Assert.Contains("A line of the transcript could not be written", log, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_ALineThatThrows_StillReturnsTheEnding_AndLogsTheTypeAlone()
    {
        _llm.Answer("Done.");

        var ending = await AnswersWith(_ => throw new InvalidOperationException("MARKERLINE")).AskAsync("what did I make", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeOutcome.Answered, ending.Outcome);
        var log = _logText.ToString();
        Assert.Contains("A line of the transcript could not be written", log, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AskTyped_IsWrittenAsTyped()
    {
        _llm.Answer("Nothing on my charts about that.");

        await AnswersWith(_lines.Add).AskTypedAsync("where is the coffee", TestContext.Current.CancellationToken);

        var line = Assert.Single(_lines);
        Assert.Equal("typed", line.Source);
        Assert.Equal("where is the coffee", line.Words);
        Assert.Equal(["Nothing on my charts about that."], line.Answer);
    }

    [Fact]
    public async Task Ask_WithNoKey_IsWrittenWithItsClip_AndNoMessages()
    {
        _keys.Keys.Clear();

        var ending = await AnswersWith(_lines.Add).AskAsync("what did I make", TestContext.Current.CancellationToken);

        var line = Assert.Single(_lines);
        Assert.Null(line.Messages);
        Assert.Null(line.Model);
        Assert.Empty(line.Requests);
        Assert.Equal([FixedLines.NoKey], line.Clips);
        Assert.Equal(ending.Text, line.Ending);
        Assert.DoesNotContain("\"messages\"", System.Text.Encoding.UTF8.GetString(TranscriptFile.Line(line)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_AnActionCarriedOut_WritesTheCallItChose()
    {
        _llm.Call(("game_action", """{"action": "deploy_landing_gear"}"""));

        await AnswersWith(_lines.Add).AskAsync("put the wheels down", TestContext.Current.CancellationToken);

        var line = Assert.Single(_lines);
        var messages = line.Messages!.Value.EnumerateArray().ToList();
        Assert.Equal(["user", "assistant"], messages.Select(m => m.GetProperty("role").GetString()));
        Assert.Equal("deploy_landing_gear", Content(messages[1])[0].GetProperty("input").GetProperty("action").GetString());
        Assert.Equal("The exchange ended: 1 actions handed on to be carried out", line.Ending);
    }

    [Fact]
    public async Task Ask_ARequestThatFails_IsWrittenWithTheMessagesItSent_AndTheFailure()
    {
        _llm.Call((LlmTools.Query, """{"sql": "SELECT activity FROM runs"}"""));
        _llm.Fail(LlmFailure.Failed, 529);

        await AnswersWith(_lines.Add).AskAsync("what did I make", TestContext.Current.CancellationToken);

        var line = Assert.Single(_lines);
        Assert.Single(line.Requests);
        Assert.Equal(3, line.Messages!.Value.GetArrayLength());
        Assert.Equal([FixedLines.NoAnswer], line.Clips);
        Assert.StartsWith("The exchange ended: a request failed", line.Ending, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ask_WithoutTheTranscript_KeepsNothing()
    {
        _llm.Answer("Done.");

        await AnswersWith(null).AskAsync("what did I make", TestContext.Current.CancellationToken);

        Assert.Empty(_lines);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task Ask_AFollowUpsMarkers_ReachNoLogAndNoFile()
    {
        using var followUps = new FollowUps(_time);
        var answers = new Answers(
            new LlmSender(_llm, _keys, _time, _log),
            new FakeGameReadings(),
            new ExchangeBudget(TimeProvider.System),
            saying => _said.Add(saying.Value!),
            (_, _) => { },
            _time,
            _log,
            store: _store,
            followUps: followUps);
        _llm.Answer("Mining made 41,000 aUEC, MARKERANSWER.");
        _llm.Answer("Salvage made 14,000 aUEC.");

        await answers.AskAsync("what did MARKERQUESTION make", TestContext.Current.CancellationToken);
        await answers.AskAsync("and MARKERFOLLOWUP", TestContext.Current.CancellationToken);

        var followUp = System.Text.Encoding.UTF8.GetString(MessagesClient.Write(_llm.Requests[1]).Span);
        Assert.Contains("MARKERQUESTION", followUp, StringComparison.Ordinal);
        Assert.Contains("MARKERANSWER", followUp, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder));
    }

    private static List<JsonElement> Content(JsonElement message) => [.. message.GetProperty("content").EnumerateArray()];

    private static TranscriptLine Line(string words) =>
        new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "spoken", words, null, null, [], [], [], "The exchange ended: timed out");
}
