namespace Mags.Voice.Phrases;

/// <summary>
/// The universe's names the speech model's prompt adds after the app's own (<see cref="PhraseTable.PromptFor"/>,
/// docs/voice-commands.md "Matching"): its places and its stock ships, each in the order the cut keeps them. They are
/// the game's names, none the player's.
/// </summary>
/// <param name="Places">The planets, moons, cities and stations the starmap shows, in that order, each by name.</param>
/// <param name="Ships">The stock ships, by name.</param>
public sealed record PromptNames(IReadOnlyList<string> Places, IReadOnlyList<string> Ships)
{
    /// <summary>No names, as with no universe's file: the prompt is <see cref="PhraseTable.Prompt"/>.</summary>
    public static PromptNames None { get; } = new([], []);

    /// <summary>The counts alone, so that the names are never printed by mistake.</summary>
    public override string ToString() => $"PromptNames {{ Places = {Places.Count}, Ships = {Ships.Count} }}";
}
