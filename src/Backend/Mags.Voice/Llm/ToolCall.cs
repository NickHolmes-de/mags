using Mags.Voice.Phrases;

namespace Mags.Voice.Llm;

/// <param name="Sql">The LLM's SQL, at most <see cref="StoreQueryTool.MostSqlCharacters"/> characters, run on the guarded connection alone (docs/crew-member-query.md).</param>
internal sealed record SqlQueryCall(string Id, string Sql) : CheckedCall(Id, LlmTools.Query);

/// <summary>A game action the LLM chose, found among the phrase table's actions (GAME-11).</summary>
internal sealed record GameActionCall(string Id, FixedPhrase Phrase) : CheckedCall(Id, LlmTools.GameAction);

/// <summary>A call of <c>ship_build</c>, which takes no input until the build model exists (docs/voice-llm-views.md "The Ship's Build").</summary>
internal sealed record ShipBuildCall(string Id) : CheckedCall(Id, LlmTools.ShipBuild);

/// <summary>
/// A call of <c>keep_note</c> (docs/crew-member-store.md "Mags's Notes"): the note checked by <see cref="NoteRules.Check"/>,
/// and the note it replaces, counted from 0, or null for a new one.
/// </summary>
internal sealed record KeepNoteCall(string Id, string Note, int? Replaces) : CheckedCall(Id, LlmTools.KeepNote);

/// <summary>A call the code refused, so that no query runs: its reason is from a fixed set in the code.</summary>
internal sealed record RefusedCall(string Id, string Name, string Reason) : CheckedCall(Id, Name);

/// <summary>
/// A call of a tool, its input checked by the code: <c>query</c>'s, <c>ship_build</c>'s, <c>keep_note</c>'s, the
/// game's action, or one the code refused, so that a tool added to the tools is a compile error until it has a case.
/// </summary>
public union ToolCall(SqlQueryCall, ShipBuildCall, KeepNoteCall, GameActionCall, RefusedCall)
{
    /// <summary>The call as every case has it, its id and its tool's name.</summary>
    public CheckedCall Checked => this switch
    {
        SqlQueryCall query => query,
        ShipBuildCall build => build,
        KeepNoteCall note => note,
        GameActionCall action => action,
        RefusedCall refused => refused,
    };

    /// <summary>Whether the call asks for the game's action, chosen or refused, rather than a tool that answers.</summary>
    public bool IsAction => this switch
    {
        SqlQueryCall => false,
        ShipBuildCall => false,
        KeepNoteCall => false,
        GameActionCall => true,
        RefusedCall refused => refused.Name == LlmTools.GameAction,
    };

    /// <summary>
    /// Whether the call reads text from the game, or might: a query, refused or not, or a tool of no known name. Such a
    /// call keeps the answer from the next exchange, an action from being carried out, and a note from being kept
    /// (GAME-16); <c>ship_build</c>'s note, <c>keep_note</c>'s result and an action's refusal are the code's own.
    /// </summary>
    public bool MayReadTheGame => this switch
    {
        SqlQueryCall => true,
        ShipBuildCall or KeepNoteCall or GameActionCall => false,
        RefusedCall refused => refused.Name is not (LlmTools.GameAction or LlmTools.ShipBuild or LlmTools.KeepNote),
    };
}
