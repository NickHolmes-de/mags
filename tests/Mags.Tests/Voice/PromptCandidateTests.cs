using Mags.Voice.Phrases;

namespace Mags.Tests.Voice;

public sealed class PromptCandidateTests
{
    /// <summary>A token a name or phrase, as the prompt joins them, so that a test can say where the cut falls.</summary>
    private static int Items(string prompt) => prompt.Split(", ").Length;

    private static readonly int Base = Items(PhraseTable.Prompt);

    [Fact]
    public void Current_IsTheAppsPromptUncut()
    {
        var current = PromptCandidate.Current(Items);

        Assert.Equal((PhraseTable.Prompt, Base, 0, 0), (current.Prompt, current.Tokens, current.Offered, current.Kept));
    }

    [Fact]
    public void Cut_EveryNameFits_KeepsThemAfterTheAppsOwn()
    {
        var candidate = PromptCandidate.Cut("makers", ["Drake Interplanetary", "Anvil Aerospace"], Items, Base + 2);

        Assert.Equal((2, 2, Base + 2), (candidate.Offered, candidate.Kept, candidate.Tokens));
        Assert.EndsWith("Everus Harbor, Drake Interplanetary, Anvil Aerospace.", candidate.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Cut_LimitReached_LeavesOutTheFirstThatDoesNotFitAndEveryOneAfter()
    {
        var candidate = PromptCandidate.Cut("yours", ["Asgard", "Long Name Of Many Words", "Zeus"], prompt => prompt.Length, PhraseTable.Prompt.Length + 10);

        Assert.Equal((3, 1), (candidate.Offered, candidate.Kept));
        Assert.EndsWith(", Asgard.", candidate.Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Zeus", candidate.Prompt, StringComparison.Ordinal);
        Assert.True(candidate.Tokens <= PhraseTable.Prompt.Length + 10);
    }

    [Fact]
    public void Cut_RepeatsAndTheAppsOwnNames_OfferedOnce()
    {
        var candidate = PromptCandidate.Cut("universe", ["Hurston", "Daymar", "daymar", " ", "Daymar "], Items, 1_000);

        Assert.Equal((1, 1), (candidate.Offered, candidate.Kept));
        Assert.Single(candidate.Prompt.Split(", "), item => item.StartsWith("Daymar", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Cut_TheAppsPromptOverTheLimit_KeepsNone()
    {
        var candidate = PromptCandidate.Cut("makers", ["Drake Interplanetary"], Items, Base - 1);

        Assert.Equal((1, 0, PhraseTable.Prompt), (candidate.Offered, candidate.Kept, candidate.Prompt));
    }

    [Fact]
    public void ToString_NeverThePrompt()
    {
        var candidate = PromptCandidate.Cut("yours", ["Made-Up Ship"], Items, 1_000);

        Assert.DoesNotContain("Made-Up Ship", candidate.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Universe_PlacesAndShips_APlaceThenAShipInTurn()
    {
        var candidate = PromptCandidate.Universe(["Daymar", "Port Tressler"], ["Arrow", "Aurora", "Avenger"], Items, 1_000);

        Assert.EndsWith("Everus Harbor, Daymar, Arrow, Port Tressler, Aurora, Avenger.", candidate.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void InTurn_ListsOfTwoLengths_TheLongerOnesRestLast() =>
        Assert.Equal(["a", "1", "b", "2", "3"], PromptCandidate.InTurn(["a", "b"], ["1", "2", "3"]));

    [Fact]
    public void PromptFor_ManyNames_HoldsEveryPhraseAndFitsTheLimit()
    {
        // Words a token each, a cruder count than the model's, which gives a word or more a token.
        static int Words(string prompt) => prompt.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Length;
        var places = Enumerable.Range(0, 300).Select(i => $"Place {i}").ToList();
        var ships = Enumerable.Range(0, 300).Select(i => $"Ship {i}").ToList();
        const int Limit = 224;

        var prompt = PhraseTable.PromptFor(places, ships, Words, Limit);

        Assert.True(Words(prompt) <= Limit, $"{Words(prompt)} tokens");
        Assert.Contains("Place 0, Ship 0", prompt, StringComparison.Ordinal);
        var items = prompt.TrimEnd('.').Split(", ");
        foreach (var phrase in PhraseTable.Commands.Select(c => c.Phrase)
            .Concat(PhraseTable.Confirmations.Select(c => c.Phrase))
            .Concat(PhraseTable.AppPhrases.Select(c => c.Phrase))
            .Concat(PhraseTable.GameNames))
        {
            Assert.Contains(phrase, items);
        }
    }

    [Fact]
    public void PromptFor_NoNames_IsTheAppsPrompt() =>
        Assert.Equal(PhraseTable.Prompt, PhraseTable.PromptFor([], [], Items, 224));

    [Fact]
    public void PromptWith_TheAppsNames_IsTheAppsPrompt() =>
        Assert.Equal(PhraseTable.Prompt, PhraseTable.PromptWith(PhraseTable.GameNames));
}
