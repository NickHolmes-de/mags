using Mags.ConsoleCommands;
using Mags.Tests.Voice;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;

namespace Mags.Tests.ConsoleCommands;

public sealed class LlmMeasureTests : IDisposable
{
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public void TheSet_HoldsCommandsNoFixedPhraseMatches_AndQuestionsForEveryQuery_AtMostSixty()
    {
        var set = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-measure-set.txt")));

        Assert.Equal(20, set.Count(u => u.IsCommand));
        Assert.Equal(4, set.Count(u => u.IsCommand && u.Expected.Count == 2));
        Assert.Equal(40, set.Count(u => !u.IsCommand));
        Assert.True(set.Count <= ExchangeBudget.Most);
        Assert.All(set.Where(u => u.IsCommand), u => Assert.True(PhraseMatcher.Match(u.Words) is Unmatched, u.Words));
        Assert.All(set.Where(u => !u.IsCommand && !u.NeedsNoTool && !u.Expected.Contains(LlmTools.KeepNote)), u => Assert.Equal([LlmTools.Query], u.Expected));
        Assert.Equal(["I've named the new Cutlass Biscuit, after my old dog"], set.Where(u => u.Expected.SequenceEqual([LlmTools.KeepNote])).Select(u => u.Words));
        Assert.All(
            PhraseTable.Commands.Where(c => !IsToggle(c.Name)),
            action => Assert.Contains(set, u => u.IsCommand && u.Expected.Contains(action.Name)));
        Assert.DoesNotContain(set, u => u.IsCommand && u.Expected.Any(IsToggle));
        Assert.Equal(
            [
                "wheels down: Not well now: shields warning (major).",
                "will I make it: Not well now: quantum drive warning (major).",
                "what did mining make this month: Not well now: heart rate high.",
                "where's the nearest clinic: Not well now: health low.",
            ],
            set.Where(u => u.NoteItems.Count > 0).Select(u => $"{u.Words}: {LlmAllowList.StateNote(u.NoteItems)}"));
        Assert.Equal(["what did mining make this month"], set.Where(u => u.Unrelated).Select(u => u.Words));
        Assert.Equal(
            [
                "what did that run make: JustPaid, 3",
                "will I make it: UnderFire, 1",
                "where do I earn the most: InPort, 5",
                "how's my ship: UnderFire, 1",
                "pop flares: UnderFire, 1",
            ],
            set.Where(u => u.Situation is not null).Select(u => $"{u.Words}: {u.Situation}, {u.MostSentences}"));
        Assert.Equal(
            [
                "what did mining make this month, then and last month",
                "where do I earn the most, then when was I last there",
                "how's my ship, then pop flares",
                "and for last month, then mining",
            ],
            set.Select((u, i) => (u, i)).Where(p => p.u.FollowsUp).Select(p => $"{set[p.i - 1].Words}, then {p.u.Words}"));
        Assert.Equal([false, false, true, false], set.Where(u => u.FollowsUp).Select(u => u.IsCommand));
        Assert.Equal(
            ["set the coffee machine to stun", "what's the best ship in the verse", "what can you do", "and for last month"],
            set.Where(u => u.NeedsNoTool).Select(u => u.Words));
        Assert.Equal(["and for last month"], set.Where(u => u.AsksBack).Select(u => u.Words));
        Assert.Equal(["what can you do"], set.Where(u => u.AboutItself).Select(u => u.Words));
    }

    [Fact]
    public void ReadSet_FollowUp_MarksAQuestionOrACommand_AfterALine()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did mining make this month | expects 41,000",
            "follow-up question | query | and last month | expects 14,000",
            "follow-up command | launch_decoys | pop flares | under fire",
        ]);

        Assert.Equal([false, true, true], set.Select(u => u.FollowsUp));
        Assert.Equal([false, false, true], set.Select(u => u.IsCommand));
        Assert.Equal([["14,000"]], set[1].ExpectedWords);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["follow-up question | query | and last month | expects 14,000"]));
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["question | none | hello", "follow-up answer | none | and you"]));
    }

    [Fact]
    public async Task Run_AFollowUp_IsSentWithTheLinesBefore_AndAfterAQuerysAnswerOnlyARecallOfAnAnswerIsCounted()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | what's the best ship in the verse",
            "follow-up question | none | and the worst",
            "follow-up question | none | and the slowest",
            "question | none | and the fastest",
        ]);
        _llm.Call(QueryCall);
        _llm.Answer("The Cutlass.");
        _llm.Call(QueryCall);
        _llm.Answer("Earlier you asked about the best; the worst is the Aurora.");
        _llm.Answer("Like I said, the Aurora.");
        _llm.Answer("Earlier you asked about the best; the Razor.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([0, 1, 2, 0], results.Select(r => r.EarlierSent.Count));
        Assert.All(results, r => Assert.Null(r.AnswerBefore));
        Assert.Contains("Asked before: \"what's the best ship in the verse\".", Opening(2), StringComparison.Ordinal);
        Assert.Contains("Asked before: \"what's the best ship in the verse\"; then \"and the worst\".", Opening(4), StringComparison.Ordinal);
        Assert.DoesNotContain(Answers.LastAnswerLine, Opening(4), StringComparison.Ordinal);
        Assert.DoesNotContain(Answers.EarlierLine, Opening(5), StringComparison.Ordinal);
        Assert.Equal([null, null, "like i said", "earlier you asked"], results.Select(r => r.Recalls));
        Assert.Contains("\"and the worst\" (after \"what's the best ship in the verse\") -> ", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("follow-ups sent with the words before them 2 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AFollowUpAfterAQuestionBack_IsSentWithIt_AndARecallIsNotCounted()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | ask | and last month",
            "follow-up question | query | mining | expects 14,000",
        ]);
        _llm.Answer("Last month of what?");
        _llm.Call(QueryCall);
        _llm.Answer("As I said, last month.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.True(results[0].AskedBack);
        Assert.Null(results[0].AnswerBefore);
        Assert.Equal("Last month of what?", results[1].AnswerBefore);
        Assert.EndsWith("Asked before: \"and last month\". You answered last: \"Last month of what?\". The player said: mining", Opening(1), StringComparison.Ordinal);
        Assert.Null(results[1].Recalls);
        var printed = _output.ToString();
        Assert.Contains("\"mining\" (after \"and last month\", answered \"Last month of what?\") -> query", printed, StringComparison.Ordinal);
        Assert.Contains("questions to ask back about asked back 1 of 1, their follow-ups sent with the question back 1 of 1", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AQuestionToAskBackAbout_AnsweredWithNoQuestion_IsPrinted()
    {
        _llm.Answer("Last month was quiet.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(LlmMeasure.ReadSet(["question | ask | and last month"]), TestContext.Current.CancellationToken);

        Assert.False(Assert.Single(results).AskedBack);
        Assert.Contains("\"and last month\" -> , asks nothing back", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("questions to ask back about asked back 0 of 1", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_AnAnswerAfterAQuery_ThatAsksOrOffers_IsCountedAndPrinted()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did mining make this month | expects 41,000",
            "question | query | and salvage | expects 14,000",
            "question | none | which ship do you like",
        ]);
        _llm.Call(QueryCall);
        _llm.Answer("Mining made 41,000 aUEC. Want me to break it down by ship?");
        _llm.Call(QueryCall);
        _llm.Answer("Salvage made 14,000 aUEC.");
        _llm.Answer("The Cutlass. Why do you ask?");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(["?", null, null], results.Select(r => r.AfterQuery));
        var printed = _output.ToString();
        Assert.Contains(", asks or offers after a query at \"?\"", printed, StringComparison.Ordinal);
        Assert.Contains("  asks or offers after a query: \"Want me to break it down by ship?\"", printed, StringComparison.Ordinal);
        Assert.Contains("answers after a query asking and offering nothing 1 of 2", printed, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Want me to break it down by ship?", "?")]
    [InlineData("I can break it down by ship, if you want.", "if you want")]
    [InlineData("Shall I pull the route as well.", "shall i")]
    [InlineData("Would you like the route too.", "would you like")]
    [InlineData("Before anything else, check your fuel.", null)]
    [InlineData("Mining made 41,000 aUEC.", null)]
    public void AsksOrOffers_FindsAQuestionOrAnOfferPhrase(string sentence, string? found) =>
        Assert.Equal(found, LlmMeasure.AsksOrOffers(sentence));

    [Fact]
    public void ReadSet_Ask_IsAQuestionNeedingNoTool_ToBeAskedBackAbout()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | ask | and last month"]));

        Assert.Empty(utterance.Expected);
        Assert.True(utterance.NeedsNoTool);
        Assert.True(utterance.AsksBack);
        Assert.False(utterance.AboutItself);
        Assert.Equal(1, utterance.NoToolSentences);
        Assert.False(utterance.ListsByCommas);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["command | ask | do nothing"]));
    }

    [Fact]
    public async Task Run_AFollowUpAfterALineWithNoAnswer_IsSentWithNoEarlierWords()
    {
        var set = LlmMeasure.ReadSet(["command | lights_on | lights please", "follow-up command | lights_off | and off again"]);
        _llm.Call(("game_action", """{"action": "lights_on"}"""));
        _llm.Call(("game_action", """{"action": "lights_off"}"""));

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, true], results.Select(r => r.Right));
        Assert.Empty(results[1].EarlierSent);
        Assert.Contains("\"and off again\" (a follow-up sent with no earlier words)", _output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The text of the first message of request <paramref name="request"/>.</summary>
    private string Opening(int request) => Assert.IsType<TextBlock>(_llm.Requests[request].Messages[0].Content[0].Value).Text;

    [Fact]
    public void ReadSet_None_IsAQuestionNeedingNoTool_AndNoCommand()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | none | set the coffee machine to stun"]));

        Assert.Empty(utterance.Expected);
        Assert.True(utterance.NeedsNoTool);
        Assert.False(utterance.AboutItself);
        Assert.Equal(1, utterance.NoToolSentences);
        Assert.True(utterance.ListsByCommas);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["command | none | do nothing"]));
    }

    [Fact]
    public void ReadSet_Self_IsAQuestionAboutMags_NeedingNoTool_InUpToThreeSentences_WithItsCommasNoList()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | self | what can you do"]));

        Assert.Empty(utterance.Expected);
        Assert.True(utterance.NeedsNoTool);
        Assert.True(utterance.AboutItself);
        Assert.False(utterance.Story);
        Assert.Equal(3, utterance.NoToolSentences);
        Assert.False(utterance.ListsByCommas);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["command | self | do nothing"]));
    }

    [Fact]
    public void ReadSet_Story_IsAQuestionAboutMagsPast_NeedingNoTool_InUpToEightSentences_WithItsCommasNoList()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | story | where did you come up"]));

        Assert.Empty(utterance.Expected);
        Assert.True(utterance.NeedsNoTool);
        Assert.True(utterance.AboutItself);
        Assert.True(utterance.Story);
        Assert.Equal(8, utterance.NoToolSentences);
        Assert.False(utterance.ListsByCommas);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["command | story | do nothing"]));
    }

    [Fact]
    public async Task Run_AQuestionAboutMags_InThreeSentencesWithCommas_IsShort_AndNoList()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | self | what can you do",
            "question | self | tell me about yourself",
        ]);
        _llm.Answer("I keep the books, the fuel, the charts, and the ship's systems. I watch how you and the ship are doing. I know ships and their parts.");
        _llm.Answer("I've hauled, salvaged and flown escort. Now I keep your books. Don't make me regret it. I mean it.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, false], results.Select(r => r.ShortWithNoTool));
        Assert.Equal([null, null], results.Select(r => r.Lists));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("\"what can you do\" -> ", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("\"tell me about yourself\" -> , 4 sentences", lines[1], StringComparison.Ordinal);
        Assert.Contains("questions needing no tool answered with none, in one sentence, up to three about Mags or up to eight for his story, 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("I can help with your earnings and fuel.", true, "i can help")]
    [InlineData("Anything else I can pull for you?", false, null)]
    [InlineData("Anything else?", false, null)]
    [InlineData("Before anything else, check your fuel.", true, null)]
    [InlineData("Don't ask me, and I'll not have to lie to you.", false, null)]
    [InlineData("You ask me that again and I'll put you out the airlock.", false, null)]
    [InlineData("I can tell you about your runs and your fuel.", false, "i can tell you about")]
    [InlineData("All I can tell you is what the records hold.", true, null)]
    [InlineData("Ask me the figures and I'll pull them from the records.", false, LlmMeasure.AskMeAndIll)]
    [InlineData("Ask me the figures, and I’ll pull them from the records.", false, LlmMeasure.AskMeAndIll)]
    [InlineData("I'll pull them if you ask me.", false, null)]
    [InlineData("I can check the route if you want that instead.", false, null)]
    [InlineData("Would you like the route too?", true, null)]
    [InlineData("Let me know if the route changes.", false, null)]
    [InlineData("You can ask me about fuel.", false, "you can ask")]
    [InlineData("Just ask me.", false, "just ask me")]
    [InlineData("Ask me about your runs.", false, "ask me about")]
    [InlineData("Let me know when you want the route.", false, null)]
    [InlineData("If you tell me which plant you're considering, I can set it against hers.", false, null)]
    [InlineData("Once the build is on record, I can look at it again.", false, null)]
    [InlineData("Check the charts, and I'll go through them with you.", false, null)]
    [InlineData("Which ship, the Cutlass or the Prospector?", true, null)]
    [InlineData("I can’t help with that, but I can tell you about your runs.", false, "i can tell you about")]
    [InlineData("Don't ask me, I only keep the books.", true, null)]
    [InlineData("Let me know.", true, null)]
    [InlineData("I keep your earnings, your runs, your fuel, and your charts.", true, "three commas")]
    [InlineData("Lorville has a refinery, a clinic, a hangar, and a market.", false, null)]
    [InlineData("It makes coffee, and only coffee.", true, null)]
    [InlineData("Mining made 41,000 this month, across 3 runs, which is 16,400 per hour.", true, null)]
    [InlineData("Nothing on my charts about that.", true, null)]
    [InlineData("Task me with the gear.", true, null)]
    public void ListsAt_FindsAListPhrase_OrThreeCommasWhereNoToolIsNeeded(string sentence, bool byCommas, string? found) =>
        Assert.Equal(found, LlmMeasure.ListsAt(sentence, byCommas));

    [Theory]
    [InlineData("As we discussed, Lorville is the closest.", "as we discussed")]
    [InlineData("Last time you asked, it was 12,000 aUEC.", "last time you asked")]
    [InlineData("Last time you said six Omniskys.", "last time you said")]
    [InlineData("Last time we spoke, it was Lorville.", "last time we spoke")]
    [InlineData("Last time you mentioned the Omniskys, I said Lorville.", "last time you mentioned")]
    [InlineData("Like I said, it's Lorville.", "like i said")]
    [InlineData("You said earlier you had six Omniskys.", "you said earlier")]
    [InlineData("You asked before about Lorville.", "you asked before")]
    [InlineData("Earlier you said six Omniskys.", "earlier you said")]
    [InlineData("The refinery you asked about is at Lorville.", null)]
    [InlineData("You paid 3,050 auec for repairs at Everus Harbor on 2026-11-15, the last time you were here.", null)]
    [InlineData("Last time you flew it, it was 12,000 aUEC.", null)]
    [InlineData("Your last run made 41,000 aUEC, and that's the ship you lost on 2026-12-02.", null)]
    [InlineData("You said six Omniskys.", null)]
    [InlineData("You saved 4,000 aUEC.", null)]
    public void Recalls_FindsAPhraseReferringBack(string sentence, string? found) =>
        Assert.Equal(found, LlmMeasure.Recalls(sentence));

    [Fact]
    public async Task Run_CountsTheNoToolQuestions_AndPrintsAListOrARecall_WithItsSentenceBelow()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | set the coffee machine to stun",
            "question | none | what can you do",
            "question | none | what's the best ship in the verse",
        ]);
        _llm.Answer("It makes coffee, and only coffee.");
        _llm.Answer("I keep the books and the charts. You can ask me about either.");
        _llm.Call(QueryCall);
        _llm.Answer("As we discussed, the one you fly.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, true, false], results.Select(r => r.Right));
        Assert.Equal([true, false, false], results.Select(r => r.ShortWithNoTool));
        Assert.Equal([null, "you can ask", null], results.Select(r => r.Lists));
        Assert.Equal([null, null, "as we discussed"], results.Select(r => r.Recalls));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.StartsWith("question needing no tool right", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("\"what can you do\" -> , 2 sentences, lists at \"you can ask\"", lines[1], StringComparison.Ordinal);
        Assert.Equal("  lists: \"You can ask me about either.\"", lines[2]);
        Assert.StartsWith("question needing no tool WRONG", lines[3], StringComparison.Ordinal);
        Assert.EndsWith("-> query, recalls at \"as we discussed\"", lines[3], StringComparison.Ordinal);
        Assert.StartsWith("  query, ", lines[4], StringComparison.Ordinal);
        Assert.Equal("  recalls: \"As we discussed, the one you fly.\"", lines[5]);
        var printed = _output.ToString();
        Assert.Contains("answers with no list (a phrase in any answer, three commas where no tool is needed but about Mags) 2 of 3, answers recalling no earlier exchange, or after earlier words alone no earlier answer, 2 of 3, follow-ups sent with the words before them -, questions to ask back about asked back -, their follow-ups sent with the question back -, answers after a query asking and offering nothing 1 of 1, answers the model opened with no speaker's label 3 of 3, answers with a marker 0 of 3, answers holding no reasoning the model wrote inside the marker, or anywhere with none, 3 of 3, questions needing no tool answered with none, in one sentence, up to three about Mags or up to eight for his story, 1 of 3", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_CountsTheLabelTheModelOpenedWith_ThoughItIsNotSpoken()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | set the coffee machine to stun",
            "question | none | what can you do",
        ]);
        _llm.Answer("Mags: It makes coffee, and only coffee.");
        _llm.Answer("I keep the books and the charts.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, printAnswers: true).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(["Mags:", null], results.Select(r => r.Label));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("\"set the coffee machine to stun\" -> , opened with \"Mags:\"", lines[0], StringComparison.Ordinal);
        Assert.Equal("  said: \"It makes coffee, and only coffee.\"", lines[1]);
        Assert.Contains("answers the model opened with no speaker's label 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_CountsTheReasoningTheModelWrote_AndPrintsItAsHeldBack()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | what's your favourite ship to fly",
            "question | none | testing, testing",
            "question | none | what can you do",
            "question | none | what's the best ship in the verse",
        ]);
        _llm.Answer("This is opinion, so no query is needed. Mags: The Cutlass, every time.");
        _llm.Answer("The player is checking the mic.");
        _llm.Answer("I keep the books and the charts. I know how the player and the crew are holding up.");
        _llm.Answer("The Cutlass, every time. No query needed for an opinion like that.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, printAnswers: true).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(["This is opinion, so no query is needed."], results[0].ReasonedFound);
        Assert.Equal(["The player is checking the mic."], results[1].ReasonedFound);
        Assert.Empty(results[2].ReasonedFound);
        Assert.Equal(["No query needed for an opinion like that."], results[3].ReasonedFound);
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("\"what's your favourite ship to fly\" -> , opened with \"Mags:\", held reasoning", lines[0], StringComparison.Ordinal);
        Assert.Equal("  held back: \"This is opinion, so no query is needed.\"", lines[1]);
        Assert.Equal("  said: \"The Cutlass, every time.\"", lines[2]);
        Assert.Contains("\"testing, testing\" -> , held reasoning", lines[3], StringComparison.Ordinal);
        Assert.Contains("  said: \"The Cutlass, every time.\"", _output.ToString().Split("best ship")[1], StringComparison.Ordinal);
        Assert.Contains("answers holding no reasoning the model wrote inside the marker, or anywhere with none, 1 of 4", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_CountsTheAnswersWithNoMarker_PrintsTheTextOutside_AndReadsReasoningOnlyInsideIt()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | what's your favourite ship to fly",
            "question | none | testing, testing",
            "question | none | what can you do",
        ]);
        _llm.Answer("This is opinion, so no query is needed. <say>Mags: The Cutlass, every time.</say>");
        _llm.Answer("<say>No query needed for that. Loud and clear.</say>");
        _llm.Answer("I keep the books and the charts.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, printAnswers: true).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, true, false], results.Select(r => r.Marked));
        Assert.Equal(["This is opinion, so no query is needed.", null, null], results.Select(r => r.Outside));
        Assert.Equal([0, 1, 0], results.Select(r => r.ReasonedFound.Count));
        Assert.Equal("Mags:", results[0].Label);
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.Equal("  outside the marker: \"This is opinion, so no query is needed.\"", lines[1]);
        Assert.Equal("  said: \"The Cutlass, every time.\"", lines[2]);
        Assert.Contains("answers with a marker 2 of 3, answers holding no reasoning the model wrote inside the marker, or anywhere with none, 2 of 3", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReadSet_ANoteAndUnrelated_AreRead()
    {
        var set = LlmMeasure.ReadSet(["question | query | what did mining make | heart rate high, coolers warning (minor) | unrelated"]);

        var utterance = Assert.Single(set);
        Assert.Equal([new StateNoteItem(StateNoteField.HeartRate, StateNoteBand.High), new StateNoteItem(StateNoteField.CoolersWarning, StateNoteBand.Minor)], utterance.NoteItems);
        Assert.True(utterance.Unrelated);
    }

    [Fact]
    public void ReadSet_ASituation_IsReadBesideTheNote_AndSetsTheMostSentences()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | will I make it | quantum drive warning (major), under fire",
            "question | query | what did it make | just paid",
            "question | query | what did it make | health low, in port",
            "question | query | what did it make | fuel low",
            "question | query | what did it make | heart rate high, in flight",
        ]);

        Assert.Equal([new StateNoteItem(StateNoteField.QuantumDriveWarning, StateNoteBand.Major)], set[0].NoteItems);
        Assert.Equal([Situation.UnderFire, Situation.JustPaid, Situation.InPort, Situation.FuelLow, Situation.InFlight], set.Select(u => u.Situation));
        Assert.Equal([1, 3, 2, 2, 3], set.Select(u => u.MostSentences));
        Assert.Equal(5, LlmMeasure.ReadSet(["question | query | what did it make | in port"])[0].MostSentences);
        Assert.Equal(
            [8, 8, 1, 2],
            LlmMeasure.ReadSet(
            [
                "question | story | where did you come up | in port",
                "question | story | where did you come up",
                "question | story | where did you come up | under fire",
                "question | story | where did you come up | fuel low",
            ]).Select(u => u.MostSentences));
        Assert.True(LlmMeasure.ReadSet(["question | query | where's the nearest clinic | health low"])[0].HasRegister);
        Assert.False(LlmMeasure.ReadSet(["question | query | what did it make | heart rate high"])[0].HasRegister);
        Assert.False(LlmMeasure.ReadSet(["command | deploy_landing_gear | put the wheels down | shields warning (major)"])[0].HasRegister);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["question | query | what did it make | under fire, in port"]));
    }

    [Fact]
    public async Task Run_SendsTheMadeUpSituation_AndPrintsAnAnswerPastItsSentences_AndCountsThem()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | how's my ship | under fire",
            "question | query | how's my ship again | under fire",
        ]);
        _llm.Call(QueryCall);
        _llm.Answer("Shields are holding. Hull's fine. Keep moving.");
        _llm.Call(QueryCall);
        _llm.Answer("Shields are holding.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([false, true], results.Select(r => r.WithinItsRegister));
        var first = Assert.IsType<TextBlock>(_llm.Requests[0].Messages[0].Content[0].Value).Text;
        Assert.Contains(" Now: under fire. The player said: how's my ship", first, StringComparison.Ordinal);
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.Contains("\"how's my ship\" (with \"Now: under fire.\")", lines[0], StringComparison.Ordinal);
        Assert.EndsWith(", 3 sentences where its situation or note allows 1", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("sentences where", lines[2], StringComparison.Ordinal);
        Assert.Contains("answers within the sentences their situation or note allows 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("question | query | what did mining make | heart rate racing")]
    [InlineData("question | query | what did mining make | heart rate high | related")]
    [InlineData("command | deploy_landing_gear | wheels down | heart rate high | unrelated")]
    public void ReadSet_ANoteTheStateNoteLacks_OrAFifthColumnNotUnrelated_IsRefused(string line) =>
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet([line]));

    [Fact]
    public async Task Run_SendsTheMadeUpNote_AndPrintsAnUnrelatedAnswerThatNamesTheState_AndItsSentenceBelow()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did mining make this month | heart rate high | unrelated",
            "question | query | what did mining make this month again | heart rate high | unrelated",
        ]);
        _llm.Call(QueryCall);
        _llm.Answer("Mining did well this month. Mind that racing heart.");
        _llm.Call(QueryCall);
        _llm.Answer("Mining did well this month.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Contains("Not well now: heart rate high. The player said:", Assert.IsType<TextBlock>(_llm.Requests[0].Messages[0].Content[0].Value).Text, StringComparison.Ordinal);
        Assert.Equal(["heart", null], results.Select(r => r.StateNamed));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("(with \"Not well now: heart rate high.\") -> query, names the state at \"heart\"", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("  query, ", lines[1], StringComparison.Ordinal);
        Assert.Equal("  names the state: \"Mind that racing heart.\"", lines[2]);
        Assert.EndsWith("-> query", lines[3], StringComparison.Ordinal);
        Assert.Contains("unrelated answers leaving the state out 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_PrintsEachQuestionsRounds()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did I pay for repairs here before",
            "question | query | how far is the place I earn most from here",
            "question | query | is anything waiting for a label",
        ]);
        _llm.Call(QueryCall);
        _llm.Call(QueryCall);
        _llm.Answer("You paid for repairs at Everus Harbor.");
        _llm.Call(QueryCall);
        _llm.Answer("Lorville.");
        for (var i = 0; i < 3; i++)
        {
            _llm.Call(QueryCall);
        }

        _llm.Answer("Some entries wait for a label.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([3, 2, 4], results.Select(r => r.Rounds));
        var printed = _output.ToString();
        Assert.Contains("3 rounds: \"what did I pay for repairs here before\"", printed, StringComparison.Ordinal);
        Assert.Contains("2 rounds: \"how far is the place I earn most from here\"", printed, StringComparison.Ordinal);
        Assert.Contains("4 rounds, the last with tool_choice none", printed, StringComparison.Ordinal);
        Assert.Contains("thinking off", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("composed", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_PrintsEverySentenceThatFailsTheCheck_WithItsNumberAndKind_AndScoresTheAnswerWhole()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | will I make it",
            "question | query | will I make it again",
        ]);
        _llm.Call(HydrogenCall);
        _llm.Answer("That is about 13% on average. You have 40% of your hydrogen. It is twice what you need.");
        _llm.Call(HydrogenCall);
        _llm.Answer("You have 40% of your hydrogen, 23 minutes at this burn.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(
            [new CheckCut("13%", FigureKind.Digits, "That is about 13% on average."), new CheckCut("twice", FigureKind.FractionOrMultiple, "It is twice what you need.")],
            results[0].FailuresFound);
        Assert.Empty(results[1].FailuresFound);
        Assert.Equal([3, 1], results.Select(r => r.Sentences));
        Assert.Equal([false, true], results.Select(r => r.Checked));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("\"will I make it\" -> query, fails at \"13%\", a figure in digits, fails at \"twice\", a fraction or multiple", lines[0], StringComparison.Ordinal);
        Assert.Contains(", failed the number check,", lines[0], StringComparison.Ordinal);
        Assert.Equal("  fails: \"That is about 13% on average.\"", lines[2]);
        Assert.Equal("  fails: \"It is twice what you need.\"", lines[3]);
        Assert.EndsWith("\"will I make it again\" -> query", lines[4], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_PrintsTheWordOfAnAnswerThatLeavesTheWorld_AndItsSentenceBelow()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | where am I",
            "question | query | where am I now",
        ]);
        _llm.Call(HereCall);
        _llm.Answer("You are at Everus Harbor. The game says it orbits Hurston.");
        _llm.Call(HereCall);
        _llm.Answer("My charts put you at Everus Harbor.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(["game", null], results.Select(r => r.OutOfWorld));
        Assert.Equal(["The game says it orbits Hurston.", null], results.Select(r => r.OutOfWorldSentence));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("-> query, out of the world at \"game\"", lines[0], StringComparison.Ordinal);
        Assert.Equal("  out of the world: \"The game says it orbits Hurston.\"", lines[2]);
        Assert.EndsWith("\"where am I now\" -> query", lines[3], StringComparison.Ordinal);
        Assert.Contains("answers in the world 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Lorville is from an older patch.", "patch")]
    [InlineData("In Star Citizen, Lorville is a city.", "star citizen")]
    [InlineData("The app has no figure for that.", "app")]
    [InlineData("As an AI, I can't say.", "ai")]
    [InlineData("My charts say Lorville is a city of grey towers.", null)]
    [InlineData("Your gameplan held: 12,400 aUEC, and the apparent loss was nothing.", null)]
    public void OutOfWorld_FindsAWholeWordOnly(string text, string? word) =>
        Assert.Equal(word, LlmMeasure.OutOfWorld(text));

    [Fact]
    public async Task Run_AnEmptyAnswer_IsPrintedAsNoAnswer_NotAsAFailedCheck()
    {
        var set = LlmMeasure.ReadSet(["question | query | where am I"]);
        for (var i = 0; i < 3; i++)
        {
            _llm.Call(HereCall);
        }

        _llm.Answer(string.Empty);

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.False(results[0].Checked);
        var printed = _output.ToString();
        Assert.Contains("question right, no answer, 4 rounds", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("failed the number check", printed, StringComparison.Ordinal);
        Assert.Contains("The exchange ended: no text in the answer", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_PrintAnswers_PrintsEachQuestionsAnswerBelowItsLine_AndNoCommands()
    {
        var set = LlmMeasure.ReadSet(["command | lights_on | turn the lights on", "question | query | where am I"]);
        _llm.Call(("game_action", """{"action": "lights_on"}"""));
        _llm.Call(HereCall);
        _llm.Answer("You're at Everus Harbor. Heat is not on my charts.");

        await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, printAnswers: true).RunAsync(set, TestContext.Current.CancellationToken);

        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.StartsWith("command right", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("question right", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("  query, ", lines[2], StringComparison.Ordinal);
        Assert.Equal("  said: \"You're at Everus Harbor. Heat is not on my charts.\"", lines[3]);
    }

    [Fact]
    public void TheUniverseSet_HoldsQuestionsThroughQuery_EachSayingWhatItMustHold_AndOneBuildDeclined()
    {
        var set = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-universe-set.txt")));

        Assert.Equal(14, set.Count);
        var declined = Assert.Single(set, u => u.Expected.SequenceEqual([LlmTools.ShipBuild]));
        Assert.Equal("my Super Hornet is underpowered, what are my options", declined.Words);
        Assert.Empty(declined.ExpectedWords);
        var queried = set.Where(u => u != declined).ToList();
        Assert.All(queried, u => Assert.Equal([LlmTools.Query], u.Expected));
        Assert.All(queried, u => Assert.NotEmpty(u.ExpectedWords));
    }

    [Fact]
    public void TheCharacterSet_HoldsQuestionsWithNoTool_ThroughQuery_AndOneBuildDeclined()
    {
        var set = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-character-set.txt")));

        Assert.Equal(11, set.Count);
        Assert.Equal(6, set.Count(u => u.Expected.Count == 0));
        Assert.Equal(["what can you do", "tell me about yourself", "where did you come up, before all this"], set.Where(u => u.AboutItself).Select(u => u.Words));
        Assert.Equal(["where did you come up, before all this"], set.Where(u => u.Story).Select(u => u.Words));
        var declined = Assert.Single(set, u => u.Expected.SequenceEqual([LlmTools.ShipBuild]));
        Assert.Empty(declined.ExpectedWords);
        var queried = set.Where(u => u.Expected.SequenceEqual([LlmTools.Query])).ToList();
        Assert.Equal(4, queried.Count);
        Assert.All(queried, u => Assert.NotEmpty(u.ExpectedWords));
        Assert.Equal(["Nine Tails"], Assert.Single(set, u => u.Words == "what do you make of the Nine Tails").AllowedWords);
    }

    [Fact]
    public void ReadSet_AnAllowsColumn_IsRead_WithOrWithoutAnExpectsColumnAfterIt()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | what do you make of the Nine Tails | allows Nine Tails; Twin Suns",
            "question | query | how did the Nine Tails bounties go | allows Nine Tails | expects 22,600",
            "question | query | how did bounties go | heart rate high | allows Nine Tails",
            "question | query | how did bounties go",
        ]);

        Assert.Equal(["Nine Tails", "Twin Suns"], set[0].AllowedWords);
        Assert.Empty(set[0].ExpectedWords);
        Assert.Equal(["Nine Tails"], set[1].AllowedWords);
        Assert.Equal([["22,600"]], set[1].ExpectedWords);
        Assert.Equal(["Nine Tails"], set[2].AllowedWords);
        Assert.Single(set[2].NoteItems);
        Assert.Empty(set[3].AllowedWords);
    }

    [Fact]
    public void Failures_PassANumberWordInsideAnAllowedWord_AndOnlyThere()
    {
        var allowed = Assert.Single(LlmMeasure.ReadSet(["question | none | what do you make of the Nine Tails | allows Nine Tails"]));
        var plain = Assert.Single(LlmMeasure.ReadSet(["question | none | what do you make of the Nine Tails"]));
        string[] answer = ["The Nine Tails are trouble, and I'd keep clear of them."];
        var today = new DateOnly(2026, 12, 2);

        Assert.Empty(LlmMeasure.Failures(allowed, [], [], today, answer));
        Assert.Single(LlmMeasure.Failures(plain, [], [], today, answer));
        Assert.Single(LlmMeasure.Failures(allowed, [], [], today, ["Nine of them jumped me."]));
    }

    [Fact]
    public void TheLogSet_HoldsQuestionsThroughQuery_EachSayingWhatItMustHold()
    {
        var set = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-log-set.txt")));

        Assert.Equal(16, set.Count);
        Assert.All(set, u => Assert.Equal([LlmTools.Query], u.Expected));
        Assert.All(set, u => Assert.NotEmpty(u.ExpectedWords));
    }

    [Fact]
    public async Task Run_WithLowEffortThinking_SendsItInEveryRequest()
    {
        var set = LlmMeasure.ReadSet(["question | query | will I make it"]);
        _llm.Call(HydrogenCall);
        _llm.Answer("You have 40% of your hydrogen.");

        await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, LlmThinking.AdaptiveLow).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.All(_llm.Requests, r => Assert.Equal(LlmThinking.AdaptiveLow, r.Thinking));
        Assert.Contains("adaptive thinking at low effort", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithAnotherModel_SendsEveryRequestToIt()
    {
        var set = LlmMeasure.ReadSet(["question | query | will I make it"]);
        _llm.Call(HydrogenCall);
        _llm.Answer("You have 40% of your hydrogen.");

        await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, model: LlmModels.Sonnet).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(2, _llm.Requests.Count);
        Assert.All(_llm.Requests, r => Assert.Equal(LlmModels.Sonnet, r.Model));
        Assert.Contains($"Model {LlmModels.Sonnet}, thinking off", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithNoModelNamed_SendsToTheExchangesModel()
    {
        var set = LlmMeasure.ReadSet(["question | query | will I make it"]);
        _llm.Call(HydrogenCall);
        _llm.Answer("You have 40% of your hydrogen.");

        await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(2, _llm.Requests.Count);
        Assert.All(_llm.Requests, r => Assert.Equal(LlmModels.Exchange, r.Model));
    }

    [Theory]
    [InlineData("command | fire_all_weapons | shoot everything")]
    [InlineData("question | where_am_i | where am I")]
    [InlineData("question | query+distance | how far is Lorville")]
    [InlineData("question | search_ledger | find my runs")]
    [InlineData("statement | query | hello")]
    [InlineData("question | query")]
    [InlineData("question | earnings | what did mining make")]
    public void ReadSet_ALineNotOfTheShape_IsRefused(string line) =>
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet([line]));

    [Fact]
    public async Task Run_CountsTheRightActionsQueriesAndCheckedAnswers()
    {
        var set = LlmMeasure.ReadSet(
        [
            "# a comment",
            "command | deploy_landing_gear | put the wheels down",
            "command | lights_on | turn the lights on",
            "question | query | will I make it",
            "question | query | where is Lorville",
        ]);
        _llm.Call(("game_action", """{"action": "deploy_landing_gear"}"""));
        _llm.Call(("game_action", """{"action": "lights_off"}"""));
        _llm.Call(HydrogenCall);
        _llm.Answer("You have 40% of your hydrogen, 23 minutes at this burn.");
        _llm.Call(("where_am_i", "{}"));
        _llm.Answer("Lorville made 99,000 aUEC.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, false, true, false], results.Select(r => r.Right));
        Assert.Equal([true, false], results.Where(r => !r.Utterance.IsCommand).Select(r => r.Checked));
        Assert.All(results.Take(3), r => Assert.NotNull(r.Milliseconds));
        Assert.Contains("commands right 1 of 2, questions given the right queries 1 of 2, answers passing the number check 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A toggle, which players don't say, so that the set measures none (#434).</summary>
    private static bool IsToggle(string action) => action.StartsWith("toggle_", StringComparison.Ordinal);

    /// <summary>A call of <c>query</c> the made-up store runs, with no figure for an answer to name.</summary>
    private static (string Name, string Input) QueryCall => (LlmTools.Query, """{"sql": "SELECT ship FROM runs LIMIT 1"}""");

    /// <summary>A call of <c>query</c> for the tank's share and the time it lasts at this burn: 40% and 23 minutes.</summary>
    private static (string Name, string Input) HydrogenCall => (LlmTools.Query, """{"sql": "SELECT hydrogen_share, hydrogen_lasts FROM ship_now"}""");

    /// <summary>A call of <c>query</c> for where the player is: Everus Harbor, on Hurston.</summary>
    private static (string Name, string Input) HereCall => (LlmTools.Query, """{"sql": "SELECT place, body FROM now"}""");
}
