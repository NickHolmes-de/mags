namespace Mags.Voice.Llm;

/// <summary>
/// A moment the code opens, at which Mags may say one thing or nothing (docs/voice-callouts.md "Mags's Moments"), in
/// the order the table gives them, which is the order one is taken when two open together.
/// </summary>
public enum Moment
{
    /// <summary>Landed where a ship was lost in an earlier session (#717).</summary>
    PlaceOfLoss,

    /// <summary>The fuel ran low in this flight, and the ship has since landed or been refilled.</summary>
    CloseCall,

    /// <summary>The ship was under fire, and two minutes have passed with neither light lit.</summary>
    FightOver,

    /// <summary>Landed at a stop at least ten minutes after the take-off.</summary>
    BackInPort,

    /// <summary>Twenty minutes in port with no exchange and nothing said by the app.</summary>
    LongQuiet,

    /// <summary>Two minutes in the universe after the session started.</summary>
    SessionStart,
}
