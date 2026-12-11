namespace Mags.Voice.Llm;

/// <summary>
/// What the game shows now, as an exchange reads it at its start (docs/voice-llm-briefing.md "The State Note"):
/// filled by the executable from the same readings and bands as <c>now</c>'s views, so that <c>Mags.Voice</c>
/// needs no reference to the game-state layer and a test stands in for it.
/// </summary>
public interface IGameReadings
{
    /// <summary>
    /// What is out of its normal band in the player's and the ship's state now, for the state note, from the same
    /// readings and bands as <c>player_now</c> and <c>ship_now</c>: nothing with no stream, nothing of the ship with none
    /// seated, and nothing of a field whose band is unknown or not yet set; and the situation, by the same read, none with
    /// no stream.
    /// </summary>
    Task<StateNow> StateNoteAsync(CancellationToken cancellation);
}
