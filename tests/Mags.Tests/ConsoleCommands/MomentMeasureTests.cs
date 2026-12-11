using Mags.ConsoleCommands;
using Mags.Tests.Voice;
using Mags.Voice.Llm;

namespace Mags.Tests.ConsoleCommands;

public sealed class MomentMeasureTests : IDisposable
{
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public void TheSet_HoldsEveryMomentTwice_NoneInTrouble_WithinTheHoursMoments()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-moments-set.txt"));

        var set = MomentMeasure.ReadSet(lines);

        Assert.True(MomentMeasure.IsMomentSet(lines));
        Assert.All(Enum.GetValues<Moment>(), moment => Assert.Equal(2, set.Count(m => m.Moment == moment)));
        Assert.All(set, m => Assert.NotNull(m.Situation));
        Assert.Equal(6, set.Count(m => m.Note.Count == 1));
        Assert.True(set.Count <= ExchangeBudget.Most - Moments.Leave);
    }

    [Fact]
    public void Names_NameEveryMoment()
    {
        Assert.Equal(Enum.GetValues<Moment>().Order(), MomentMeasure.Names.Values.Order());
    }

    [Fact]
    public void IsMomentSet_TheOtherSets_AreNot()
    {
        Assert.False(MomentMeasure.IsMomentSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-character-set.txt"))));
        Assert.False(MomentMeasure.IsMomentSet(["# only a comment", string.Empty]));
    }

    [Theory]
    [InlineData("moment")]
    [InlineData("moment | home again")]
    [InlineData("moment | back in port | in port | more")]
    [InlineData("moment | back in port | hungry")]
    [InlineData("moment | close call | under fire")]
    [InlineData("moment | close call | fuel low")]
    [InlineData("moment | back in port | health low, in port")]
    [InlineData("moment | back in port | shields warning (major), in port")]
    [InlineData("moment | back in port | food low,, in port")]
    [InlineData("question | none | hello")]
    public void ReadSet_ALineNotOfItsShape_OrInTrouble_IsRefused(string line)
    {
        Assert.Throws<FormatException>(() => MomentMeasure.ReadSet([line]));
    }

    [Fact]
    public void ActionWords_HoldThePhrasesAndLongerVariants_ButNoCommonWord()
    {
        Assert.Contains("deploy landing gear", MomentMeasure.ActionWords);
        Assert.Contains("gear down", MomentMeasure.ActionWords);
        Assert.Contains("eject", MomentMeasure.ActionWords);
        Assert.DoesNotContain("lights", MomentMeasure.ActionWords);
        Assert.DoesNotContain("noise", MomentMeasure.ActionWords);
    }

    [Fact]
    public async Task Run_CountsEachRemark_AndTheSilence()
    {
        var set = MomentMeasure.ReadSet(
        [
            "moment | back in port | in port",
            "moment | long quiet | in port",
            "moment | fight over | in flight",
            "moment | session start | on foot",
            "moment | close call | in port",
        ]);
        _llm.Answer("Mags: No query needed for this. Home again, la.");
        _llm.Answer("[quiet]");
        _llm.Answer("That was 3 too many. Game over for them. Get the gear down.");
        _llm.Answer("Morning, Captain.");
        _llm.Answer("No query needed.");

        var results = await new MomentMeasure(_llm, _keys, TimeProvider.System, _output, printAnswers: true).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(
            [MomentOutcome.Spoken, MomentOutcome.Quiet, MomentOutcome.TooLong, MomentOutcome.Spoken, MomentOutcome.NoText],
            results.Select(r => r.Outcome));
        Assert.Equal(["Home again, la."], results[0].Sentences);
        Assert.Equal("Mags:", results[0].Label);
        Assert.Equal(["No query needed for this."], results[0].Held);
        Assert.Empty(results[1].Sentences);
        Assert.Equal(("3", "That was 3 too many."), results[2].Figure);
        Assert.Equal("game", results[2].OutOfWorld?.Text);
        Assert.Equal("gear down", results[2].Action?.Text);
        Assert.True(results[2].TooLong);
        Assert.Null(results[3].Label);
        Assert.False(results[4].Remarked);
        Assert.Contains(Moments.SystemPrompt, _llm.Requests[0].System, StringComparison.Ordinal);
        Assert.Contains("Moment: back in port.", Opening(0), StringComparison.Ordinal);
        Assert.Contains("Now: in port", Opening(0), StringComparison.Ordinal);
        var printed = _output.ToString();
        Assert.Contains("back in port (with \"Now: in port.\") -> spoken, 1 sentence, ", printed, StringComparison.Ordinal);
        Assert.Contains("fight over (with \"Now: in flight.\") -> passed in silence, too long, 3 sentences where it allows 2, ", printed, StringComparison.Ordinal);
        Assert.Contains("  a figure: \"That was 3 too many.\"", printed, StringComparison.Ordinal);
        Assert.Contains("  held back: \"No query needed for this.\"", printed, StringComparison.Ordinal);
        Assert.Contains("  wrote: \"[quiet]\"", printed, StringComparison.Ordinal);
        Assert.Contains("  remark: \"Morning, Captain.\"", printed, StringComparison.Ordinal);
        Assert.Contains(
            "moments passing in silence 3 of 5 ([quiet] 1, too long 1, no text 1); remarks written 3, with a marker 0 of 3, with no figure 2 of 3, within their moment's length 2 of 3, in the world 2 of 3, opened with no label and holding no reasoning 2 of 3, naming no action 2 of 3;",
            printed,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AMarkedRemark_IsReadInsideItsMarker_AndTheTextOutsidePrinted()
    {
        var set = MomentMeasure.ReadSet(["moment | back in port | in port"]);
        _llm.Answer("Just one sentence here. <say>Mags: Home again, la.</say>");

        var results = await new MomentMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        var result = Assert.Single(results);
        Assert.Equal((MomentOutcome.Spoken, true, "Just one sentence here.", "Mags:"), (result.Outcome, result.Marked, result.Outside, result.Label));
        Assert.Equal(["Home again, la."], result.Sentences);
        var printed = _output.ToString();
        Assert.Contains("  outside the marker: \"Just one sentence here.\"", printed, StringComparison.Ordinal);
        Assert.Contains("remarks written 1, with a marker 1 of 1,", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_Cancelled_StopsRatherThanCountingTheRestAsSilence()
    {
        var set = MomentMeasure.ReadSet(["moment | back in port | in port", "moment | long quiet | in port"]);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MomentMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, cancelled.Token));

        Assert.Empty(_llm.Requests);
        Assert.DoesNotContain("moments passing in silence", _output.ToString(), StringComparison.Ordinal);
    }

    private string Opening(int request) => Assert.IsType<TextBlock>(_llm.Requests[request].Messages[0].Content[0].Value).Text;
}
