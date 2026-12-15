namespace Mags.Voice.Audio;

/// <summary>
/// A microphone Windows has connected: its ID, its name, and whether it is Windows' default for calls.
/// </summary>
public sealed record AudioDevice(string Id, string Name, bool IsDefault);
