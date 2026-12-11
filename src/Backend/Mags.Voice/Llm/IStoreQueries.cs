namespace Mags.Voice.Llm;

/// <summary>
/// Runs the LLM's <c>query</c> (docs/crew-member-query.md): the app's over the crew member's store, made fresh first, and
/// <c>measure-llm</c>'s over a made-up one.
/// </summary>
public interface IStoreQueries
{
    /// <summary>
    /// Runs the SQL, and gives its result or the error the LLM is answered with: a refusal of the guards, or
    /// <see cref="StoreQueryTool.NoStore"/> when the store can't be read.
    /// </summary>
    Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation);

    /// <summary>
    /// The names of the universe's ships, components and items (docs/voice-llm.md "One Exchange"), read through the same guarded connection and
    /// kept until the universe's database is written again; <see cref="UniverseNames.None"/> when the store can't be read.
    /// </summary>
    Task<UniverseNames> NamesAsync(CancellationToken cancellation);

    /// <summary>
    /// What the briefing of the moment takes from the store (docs/voice-llm-briefing.md "Where and the Ship"), read through its views on the same guarded connection, <c>now</c> written first;
    /// <see cref="BriefingFacts.None"/> when the store can't be read.
    /// </summary>
    Task<BriefingFacts> BriefingAsync(CancellationToken cancellation);
}
