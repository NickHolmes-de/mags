using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// The request as <see cref="MessagesClient.Write"/> writes it, pinned byte for byte by its SHA-256, so that a change to
/// how it is written (UTF-8 names, a tool's result carried as UTF-8) can't change what is sent. Every kind of block is
/// in it, with text that JSON escapes: quotes, a line break, markup, accents and a character outside the BMP.
/// </summary>
public class MessagesClientWriteTests
{
    private const string Awkward = "café \"Noir\" <b> & 'x' \n\t 😀 — naïve";

    private static ToolResultBlock Result(string id, string json, bool error) => new(id, Encoding.UTF8.GetBytes(json), error);

    [Fact]
    public void Write_EveryKindOfBlock_IsTheSameBytesAsBefore()
    {
        var request = new LlmRequest(
            LlmModels.Exchange,
            1024,
            "system " + Awkward,
            LlmTools.All,
            [
                new("user", [new TextBlock("what did I make " + Awkward)]),
                new("assistant", [
                    new ThinkingBlock(string.Empty, "c2lnbmF0dXJl"),
                    new RedactedThinkingBlock("ZW5jcnlwdGVk"),
                    new ToolUseBlock("toolu_1", "earnings", JsonElement.Parse("""{"period":"this_month","by":"ship","note":"éé <<"}""")),
                ]),
                new("user", [
                    Result("toolu_1", """{"groups":[{"ship":"Café \"Noir\" <b> 😀","profit":"41,000"}],"note":"line\nbreak"}""", false),
                    Result("toolu_2", """{"error":"x"}""", true),
                ]),
            ],
            ToolChoiceNone: false,
            LlmThinking.AdaptiveLow);

        Assert.Equal("62cd276db1216812166f4c86b67703f8", Hash(MessagesClient.Write(request)));
    }

    [Fact]
    public void Write_TheLastRequestWithNoTools_IsTheSameBytesAsBefore()
    {
        var request = new LlmRequest(LlmModels.Exchange, 512, "system", [], [new("user", [new TextBlock(Awkward)])], ToolChoiceNone: true);

        Assert.Equal("9b3c7fe90a84be9a2a10f9980348bebb", Hash(MessagesClient.Write(request)));
    }

    [Fact]
    public async Task ReadEvents_ReadAByteAtATimeWithCarriageReturns_GivesTheTextAndTheToolUse()
    {
        var events = string.Join(
            "\r\n",
            "event: message_start",
            """data: {"type":"message_start","message":{"usage":{"input_tokens":40,"cache_read_input_tokens":7}}}""",
            string.Empty,
            """data: {"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Café \"Noir\"\n "}}""",
            """data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"😀 done."}}""",
            """data: {"index":1,"type":"content_block_start","content_block":{"name":"usual_fuel","type":"tool_use","id":"toolu_1","input":{}}}""",
            """data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"ship\":"}}""",
            """data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"\"é\"}"}}""",
            """data: {"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":20}}""",
            """data: {"type":"message_stop"}""");
        var streamed = new StringBuilder();

        var response = await MessagesClient.ReadEventsAsync(new TrickleStream(Encoding.UTF8.GetBytes(events)), piece => streamed.Append(piece), TestContext.Current.CancellationToken);

        Assert.Equal("Café \"Noir\"\n 😀 done.", streamed.ToString());
        Assert.Equal(new TextBlock("Café \"Noir\"\n 😀 done."), response.Content[0].Value);
        var use = Assert.IsType<ToolUseBlock>(response.Content[1].Value);
        Assert.Equal(("toolu_1", "usual_fuel", "é"), (use.Id, use.Name, use.Input.GetProperty("ship").GetString()));
        Assert.Equal(("tool_use", 40, 20, 7), (response.StopReason, response.InputTokens, response.OutputTokens, response.CacheReadTokens));
    }

    /// <summary>A stream that gives one byte a read, so that every line and character is split across reads.</summary>
    private sealed class TrickleStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, 1)], cancellationToken);
    }

    /// <summary>The first 128 bits of the bytes' SHA-256, enough to tell any change.</summary>
    private static string Hash(ReadOnlyMemory<byte> written) => Convert.ToHexStringLower(SHA256.HashData(written.Span))[..32];
}
