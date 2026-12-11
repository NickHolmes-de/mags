using System.Globalization;
using Mags.Logging;
using Mags.Voice.Phrases;

namespace Mags.Voice.Recognition;

/// <summary>
/// Turns a clip into text and matches it against the phrases (docs/voice-commands.md "Matching"), handing what was said
/// to <c>heard</c>, and first the text of any utterance but no speech to <c>shown</c>, for the overlay (docs/overlay.md
/// "The Voice Panel"). The text is held in memory only, until it is handed on (DATA-19): the log names the times, the
/// count of parts and each command matched by its name, never the words.
/// </summary>
/// <remarks>
/// One lock guards the model and whether a clip is with it, held only briefly, so that <see cref="Unload"/> never waits
/// for a clip: the model is then freed by the clip's worker once it is done (docs/app.md "Shutting Down").
/// </remarks>
public sealed class Recogniser(ISpeechLoader loader, Action<Utterance> heard, TimeProvider time, AppLog log, Action<string>? shown = null) : IClipRecogniser
{
    private readonly Lock _gate = new();
    private ISpeechToText? _speech;

    // Raised by each Unload, so that a clip recognised across the exit is dropped.
    private int _generation;

    // Whether a clip is with the model, and whether it is to be freed once that clip is done.
    private bool _busy;
    private bool _freeWhenDone;

    // The universe's names last given, and whether the model's prompt was built from them yet.
    private PromptNames _names = PromptNames.None;
    private bool _namesPending;

    public VoiceStatus? Load()
    {
        lock (_gate)
        {
            if (_speech is not null)
            {
                return null;
            }

            var start = time.GetTimestamp();
            try
            {
                _speech = loader.Load();
            }
            catch (SpeechLoadException e)
            {
                log.Warning($"Push-to-talk did not start, since the speech-to-text can't be loaded: {e.Message}");
                return e.Problem.Status;
            }

            log.Info(string.Create(CultureInfo.InvariantCulture, $"The speech model loaded in {Milliseconds(start)} ms"));

            // No clip is with a model being loaded, so the prompt is built here, counted in its own tokens.
            _namesPending = !UsePrompt(_speech, _names);
            return null;
        }
    }

    /// <summary>
    /// Gives the universe's names the prompt is built from (docs/voice-commands.md "Matching"): at once into a model
    /// being loaded, and otherwise before the next clip, so that a clip is never heard under a prompt being replaced,
    /// since the model is not thread-safe. The same names again change nothing.
    /// </summary>
    public void UseNames(PromptNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        lock (_gate)
        {
            if (names.Places.SequenceEqual(_names.Places, StringComparer.Ordinal) && names.Ships.SequenceEqual(_names.Ships, StringComparer.Ordinal))
            {
                return;
            }

            (_names, _namesPending) = (names, true);
        }
    }

    /// <summary>
    /// Recognises a clip, outside the lock, and hands what it said on, inside it, unless the model was unloaded
    /// meanwhile, as at the app's exit, so that a clip recognised across the exit is never carried out
    /// (docs/voice-llm.md "One Exchange"). <c>heard</c> only posts, so the lock is held no longer for it.
    /// </summary>
    public void Recognise(ReadOnlyMemory<float> clip, long releasedAt)
    {
        ISpeechToText speech;
        int generation;
        PromptNames? names = null;
        lock (_gate)
        {
            if (_speech is null || _freeWhenDone)
            {
                return;
            }

            speech = _speech;
            generation = _generation;
            _busy = true;
            if (_namesPending)
            {
                (names, _namesPending) = (_names, false);
            }
        }

        ISpeechToText? free = null;
        try
        {
            // The model is this clip's alone now, so the prompt is replaced before it is heard.
            if (names is not null && !UsePrompt(speech, names))
            {
                // Tried again before the next clip, unless other names came meanwhile.
                lock (_gate)
                {
                    _namesPending |= ReferenceEquals(names, _names);
                }
            }

            var text = speech.Transcribe(clip.Span);
            var toText = Milliseconds(releasedAt);
            var utterance = PhraseMatcher.Match(text);
            if (utterance is Unmatched unmatched)
            {
                utterance = unmatched with { ReleasedAt = releasedAt };
            }

            var toCommands = Milliseconds(releasedAt);
            log.Info(string.Create(CultureInfo.InvariantCulture, $"Recognised {toText} ms after the release, matched {toCommands} ms after: {Describe(utterance)}"));
            lock (_gate)
            {
                if (generation == _generation)
                {
                    if (shown is not null && utterance is not NoSpeech)
                    {
                        shown(PhraseMatcher.Shown(text));
                    }

                    heard(utterance);
                }
                else
                {
                    log.Info("A clip recognised as the app exits was dropped");
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _busy = false;
                if (_freeWhenDone)
                {
                    (free, _speech, _freeWhenDone) = (_speech, null, false);
                }
            }

            Free(free);
        }
    }

    public void Unload()
    {
        ISpeechToText? free = null;
        lock (_gate)
        {
            _generation++;
            if (_busy)
            {
                _freeWhenDone = _speech is not null;
            }
            else
            {
                (free, _speech) = (_speech, null);
            }
        }

        Free(free);
    }

    /// <summary>
    /// Gives the model the prompt <see cref="PhraseTable.PromptFor"/> builds from <paramref name="names"/>, cut in its own
    /// tokens. The log names the counts, never a name or the prompt (DATA-19). A failure keeps the prompt the model
    /// has, so that a clip is still heard, and is logged by its type.
    /// </summary>
    /// <returns>Whether the prompt was replaced.</returns>
    private bool UsePrompt(ISpeechToText speech, PromptNames names)
    {
        try
        {
            var prompt = PromptCandidate.Universe(names.Places, names.Ships, speech.Tokens, speech.PromptLimit);
            speech.UsePrompt(prompt.Prompt);
            log.Info(string.Create(CultureInfo.InvariantCulture, $"The speech model's prompt holds {prompt.Kept} of the universe's {prompt.Offered} names, {prompt.Tokens} tokens"));
            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log.Warning($"The speech model's prompt was kept, since the new one can't be built: {e.GetType().Name}");
            return false;
        }
    }

    private void Free(ISpeechToText? speech)
    {
        if (speech is not null)
        {
            speech.Dispose();
            log.Info("The speech model was freed");
        }
    }

    /// <summary>What the log may say of an utterance: its parts' count and the names of what matched, never its words.</summary>
    internal static string Describe(Utterance utterance) => utterance switch
    {
        NoSpeech => "no speech, dropped",
        HeardCommands c => string.Create(CultureInfo.InvariantCulture, $"parts {c.Phrases.Count}, commands {string.Join(", ", c.Phrases.Select(p => p.Name))}"),
        HeardWholePhrase w => $"the phrase {w.Phrase.Name}",
        Unmatched u => string.Create(CultureInfo.InvariantCulture, $"parts {u.Parts}, matched nothing, handed on"),
    };

    private long Milliseconds(long since) => (long)time.GetElapsedTime(since).TotalMilliseconds;
}
