namespace Mags.Voice.Llm;

/// <summary>
/// The moment the player is in, which sets how Mags speaks and never what it says (docs/voice-llm-briefing.md "The
/// Situation", docs/crew-member-speech.md "The Tone From the Situation"), in the order the first that holds is chosen.
/// </summary>
public enum Situation
{
    UnderFire,
    JustDied,
    FuelLow,
    JustPaid,
    InPort,
    InFlight,
    OnFoot,
}
