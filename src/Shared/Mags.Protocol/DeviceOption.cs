namespace Mags.Protocol;

/// <summary>
/// A connected microphone Audio offers (docs/voice-listening.md "The Audio"): its Windows <paramref name="Id"/>, which
/// <see cref="UiMessage.SetMicrophone"/> names, its
/// <paramref name="Name"/>, and whether it is Windows' default for its use. Neither the name nor the ID is logged.
/// </summary>
public sealed record DeviceOption(string Id, string Name, bool IsDefault);
