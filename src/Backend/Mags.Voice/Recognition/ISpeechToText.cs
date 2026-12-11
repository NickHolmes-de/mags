namespace Mags.Voice.Recognition;

/// <summary>
/// The speech-to-text, loaded with the app (docs/voice.md "Loading Voice"), so that a test feeds made-up text in its place. Disposing
/// it frees the model. Not thread-safe: <see cref="Recogniser"/> gives it a prompt only between clips.
/// </summary>
public interface ISpeechToText : IDisposable
{
    /// <summary>The most tokens of a prompt the model keeps: the last ones, the rest cut from its start.</summary>
    int PromptLimit { get; }

    /// <summary>The count of the model's tokens in <paramref name="prompt"/>.</summary>
    int Tokens(string prompt);

    /// <summary>Replaces the prompt every later clip is heard under; <see cref="Phrases.PhraseTable.Prompt"/> until then.</summary>
    void UsePrompt(string prompt);

    /// <summary>The text of a clip of 16 kHz mono samples between -1 and 1, in memory only (DATA-18).</summary>
    string Transcribe(ReadOnlySpan<float> samples);
}
