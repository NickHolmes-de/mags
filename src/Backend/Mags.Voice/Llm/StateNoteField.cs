namespace Mags.Voice.Llm;

/// <summary>
/// A field of the state note (docs/voice-llm-briefing.md "The State Note"): a vital, the hull or the shields, or a
/// system's warning light. The note is built from these and <see cref="StateNoteBand"/> alone, so that no text from the
/// game can enter it.
/// </summary>
public enum StateNoteField
{
    Health,
    Oxygen,
    BodyTemperature,
    HeartRate,
    Hull,
    Shields,
    Food,
    Drink,
    PowerWarning,
    WeaponsWarning,
    ThrustersWarning,
    ShieldsWarning,
    CoolersWarning,
    QuantumDriveWarning,
    RadarWarning,
}
