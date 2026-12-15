using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Mags.Voice.Llm;

/// <summary>
/// One exchange as the transcript keeps it (docs/app-files.md "The Transcript", DATA-30): what was heard or typed, the
/// messages as sent, each request's counts and time, what was said and how it ended. The system prompt and the tools
/// are left out, since they are the build's and the same in every line. Only a build published with the transcript
/// writes one; its text is never shown, so that no log can carry it (DATA-19).
/// </summary>
/// <param name="Source"><c>spoken</c>, <c>typed</c>, or <c>moment</c> for a moment's exchange.</param>
/// <param name="Words">The player's words as recognised or typed; for a moment, its fixed line.</param>
/// <param name="Model">The model the requests went to; none when no request was sent.</param>
/// <param name="Messages">
/// Every message the last request sent, as the request wrote it, then the last response's blocks as the LLM's message,
/// so that each round's tool calls with their input and each result or refusal sent back are there in order; none when
/// no request was sent.
/// </param>
/// <param name="Requests">Each request answered, in order.</param>
/// <param name="Answer">The answer as shown, sentence by sentence.</param>
/// <param name="Clips">The fixed lines shown, by name, in order, named Clips so that the transcripts already on disk keep their shape.</param>
/// <param name="Ending">How the exchange ended, in the log's words.</param>
public sealed record TranscriptLine(
    DateTimeOffset Started,
    DateTimeOffset Ended,
    string Source,
    string Words,
    string? Model,
    JsonElement? Messages,
    IReadOnlyList<TranscriptRequest> Requests,
    IReadOnlyList<string> Answer,
    IReadOnlyList<string> Clips,
    string Ending)
{
    public override string ToString() => "TranscriptLine";

    /// <summary>
    /// Every message <paramref name="request"/> sent, as <see cref="MessagesClient"/> writes them, then the blocks of
    /// <paramref name="response"/> as the LLM's message; null when no request was sent.
    /// </summary>
    internal static JsonElement? MessagesOf(LlmRequest? request, LlmResponse? response)
    {
        if (request is null)
        {
            return null;
        }

        IEnumerable<LlmMessage> all = response is null
            ? request.Messages
            : [.. request.Messages, new LlmMessage("assistant", response.Content)];
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            MessagesClient.WriteMessages(json, all);
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }
}
