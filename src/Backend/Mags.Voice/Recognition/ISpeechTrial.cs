namespace Mags.Voice.Recognition;

/// <summary>
/// The speech-to-text with its prompt given at each clip, for <c>voice measure-names</c>, which hears the same clips
/// under several prompts (docs/voice-listening.md "Measuring the Names Heard"). The app's own recognition uses
/// <see cref="ISpeechToText"/>, whose prompt is replaced only between clips.
/// </summary>
public interface ISpeechTrial : IDisposable
{
    /// <summary>The most tokens of a prompt the model keeps: the last ones, the rest cut from its start.</summary>
    int PromptLimit { get; }

    /// <summary>The count of the model's tokens in <paramref name="prompt"/>.</summary>
    int Tokens(string prompt);

    /// <summary>The text of a clip of 16 kHz mono samples between -1 and 1, heard under <paramref name="prompt"/>, in memory only (DATA-18).</summary>
    string Transcribe(ReadOnlySpan<float> samples, string prompt);
}
