using System.Text.Json;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>Stands in for the Messages API: answers each request with the next made-up response, and keeps the requests.</summary>
internal sealed class FakeLlmClient : ILlmClient
{
    public Queue<Func<LlmRequest, Action<string>?, CancellationToken, Task<LlmResponse>>> Responses { get; } = new();

    public List<LlmRequest> Requests { get; } = [];

    public List<string> Keys { get; } = [];

    public Task<LlmResponse> SendAsync(LlmRequest request, string key, Action<string>? text, CancellationToken cancellation)
    {
        Requests.Add(request);
        Keys.Add(key);
        return Responses.TryDequeue(out var next) ? next(request, text, cancellation) : throw new LlmException(LlmFailure.Failed, 500);
    }

    /// <summary>Answers with text, streamed in two pieces.</summary>
    public void Answer(string text) => Responses.Enqueue((_, stream, _) =>
    {
        var half = text.Length / 2;
        stream?.Invoke(text[..half]);
        stream?.Invoke(text[half..]);
        return Task.FromResult(new LlmResponse([new TextBlock(text)], "end_turn", 100, 20));
    });

    /// <summary>Answers with text streamed in the pieces given.</summary>
    public void AnswerInPieces(params string[] pieces) => Responses.Enqueue((_, stream, _) =>
    {
        foreach (var piece in pieces)
        {
            stream?.Invoke(piece);
        }

        return Task.FromResult(new LlmResponse([new TextBlock(string.Concat(pieces))], "end_turn", 100, 20));
    });

    /// <summary>
    /// Answers with text streamed in two pieces, the first up to and with its first sentence's stop and space, and calls
    /// <paramref name="between"/> between them, so that a test can see what was spoken before the response ended.
    /// </summary>
    public void Answer(string text, Action between) => Responses.Enqueue((_, stream, _) =>
    {
        var cut = text.IndexOf(". ", StringComparison.Ordinal) + 2;
        stream?.Invoke(text[..cut]);
        between();
        stream?.Invoke(text[cut..]);
        return Task.FromResult(new LlmResponse([new TextBlock(text)], "end_turn", 100, 20));
    });

    /// <summary>Answers with text streamed whole, then tool calls, each a name and its input as JSON.</summary>
    public void TextThenCall(string text, params (string Name, string Input)[] calls) => Responses.Enqueue((_, stream, _) =>
    {
        stream?.Invoke(text);
        return Task.FromResult(new LlmResponse(
            [new TextBlock(text), .. calls.Select((c, i) => (LlmBlock)new ToolUseBlock($"toolu_{i}", c.Name, JsonElement.Parse(c.Input)))],
            "tool_use",
            100,
            20));
    });

    /// <summary>Answers with tool calls, each a name and its input as JSON.</summary>
    public void Call(params (string Name, string Input)[] calls) => Responses.Enqueue((_, _, _) =>
        Task.FromResult(new LlmResponse(
            [.. calls.Select((c, i) => (LlmBlock)new ToolUseBlock($"toolu_{i}", c.Name, JsonElement.Parse(c.Input)))],
            "tool_use",
            100,
            20)));

    /// <summary>Fails the next request.</summary>
    public void Fail(LlmFailure failure, int? status = null) => Responses.Enqueue((_, _, _) => throw new LlmException(failure, status));

    /// <summary>Waits until the request's token is cancelled, as a request that never answers.</summary>
    public void Hang() => Responses.Enqueue(async (_, _, cancellation) =>
    {
        await Task.Delay(Timeout.Infinite, cancellation);
        throw new InvalidOperationException();
    });
}

/// <summary>Stands in for the game's readings: a made-up state note and situation.</summary>
internal sealed class FakeGameReadings : IGameReadings
{
    /// <summary>What the state note's read gives; nothing, all well, by default.</summary>
    public IReadOnlyList<StateNoteItem> Note { get; set; } = [];

    /// <summary>The situation the same read gives; none by default.</summary>
    public Situation? Situation { get; set; }

    /// <summary>What has happened this session, by the same read; none by default.</summary>
    public SessionEvents? Session { get; set; }

    /// <summary>Thrown by the state note's read, when set.</summary>
    public Exception? NoteFails { get; set; }

    /// <summary>How many times the state note was read.</summary>
    public int NoteReads { get; private set; }

    public Task<StateNow> StateNoteAsync(CancellationToken cancellation)
    {
        NoteReads++;
        return NoteFails is { } failure ? Task.FromException<StateNow>(failure) : Task.FromResult(new StateNow(Note, Situation, Session));
    }
}

/// <summary>
/// Stands in for the store's <c>query</c>: one made-up result for every SQL, each SQL kept. Its values and names are
/// allowed as <see cref="StoreQueryTool"/>'s are: every value sent and the count, and the names from the game.
/// </summary>
internal sealed class FakeStoreQueries : IStoreQueries
{
    public List<string> Calls { get; } = [];

    /// <summary>The result's columns.</summary>
    public string[] Columns { get; set; } = ["activity", "profit_auec", "rate_per_hour"];

    /// <summary>The result's rows, each value as the result writes it.</summary>
    public string[][] Rows { get; set; } = [["mining", "41,000", "16,400"]];

    /// <summary>The names from the game the result holds, which the number check reads as names.</summary>
    public string[] Names { get; set; } = [];

    /// <summary>The universe's names, which give the first request its names' line.</summary>
    public UniverseNames Held { get; set; } = UniverseNames.None;

    public Task<UniverseNames> NamesAsync(CancellationToken cancellation) => Task.FromResult(Held);

    /// <summary>What the store gives the briefing; nothing by default.</summary>
    public BriefingFacts Briefing { get; set; } = BriefingFacts.None;

    /// <summary>Thrown by the briefing's read, when set.</summary>
    public Exception? BriefingFails { get; set; }

    public Task<BriefingFacts> BriefingAsync(CancellationToken cancellation) =>
        BriefingFails is { } failure ? Task.FromException<BriefingFacts>(failure) : Task.FromResult(Briefing);

    public Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation)
    {
        Calls.Add(sql);
        var count = Rows.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteStartArray("columns");
            foreach (var column in Columns)
            {
                json.WriteStringValue(column);
            }

            json.WriteEndArray();
            json.WriteStartArray("rows");
            foreach (var row in Rows)
            {
                json.WriteStartArray();
                foreach (var value in row)
                {
                    json.WriteStringValue(value);
                }

                json.WriteEndArray();
            }

            json.WriteEndArray();
            json.WriteString("count", count);
            json.WriteEndObject();
        }

        return Task.FromResult(new StoreQueryRun(sql, buffer.WrittenMemory.ToArray(), Names, [.. Rows.SelectMany(r => r), count], null, TimeSpan.Zero));
    }
}
