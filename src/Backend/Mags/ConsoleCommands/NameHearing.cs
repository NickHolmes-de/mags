using System.Globalization;
using Mags.App;
using Mags.Ledger;
using Mags.Places;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;
using Mags.Voice.Speaking;

namespace Mags.ConsoleCommands;

/// <summary>
/// The names <c>voice measure-names</c> offers its candidate prompts and says in its clips, by source, each in the
/// order a candidate's cut keeps them (docs/voice-listening.md "Measuring the Names Heard"). The player's ships and
/// stops are held in memory only, and never printed (DATA-19).
/// </summary>
/// <param name="Makers">The ships' makers, the one with the most stock ships first.</param>
/// <param name="Ships">The universe's stock ships, by name.</param>
/// <param name="Places">The universe's planets, moons, cities and stations the starmap shows, in that order, each by name.</param>
/// <param name="YourShips">The ships of the ledger's contexts, the one last sat in first.</param>
/// <param name="YourStops">The ledger's stops the store names, the one last reached first.</param>
internal sealed record NameSets(
    IReadOnlyList<string> Makers,
    IReadOnlyList<string> Ships,
    IReadOnlyList<string> Places,
    IReadOnlyList<string> YourShips,
    IReadOnlyList<string> YourStops)
{
    private static readonly PlaceKind[] SaidKinds = [PlaceKind.Planet, PlaceKind.Moon, PlaceKind.City, PlaceKind.Station];

    /// <summary>The sets from the universe's stock ships, its stores of places, the first knowing a stop naming it, and the ledger's records.</summary>
    public static NameSets Gather(IReadOnlyList<UniverseShip> ships, IReadOnlyList<PlaceStore> stores, IReadOnlyList<LedgerRecord> records)
    {
        ArgumentNullException.ThrowIfNull(ships);
        ArgumentNullException.ThrowIfNull(stores);
        ArgumentNullException.ThrowIfNull(records);

        var makers = ships
            .Select(s => SpokenText.Name(s.Manufacturer))
            .Where(m => m.Length > 0)
            .GroupBy(m => m, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .ToList();
        var universeShips = Distinct(ships.Select(s => SpokenText.Name(s.Ship)).Order(StringComparer.Ordinal));
        var places = Distinct(stores
            .SelectMany(s => s.Places)
            .Where(p => p.Shown && SaidKinds.Contains(p.Kind))
            .OrderBy(p => Array.IndexOf(SaidKinds, p.Kind))
            .ThenBy(p => SpokenText.Name(p.Name), StringComparer.Ordinal)
            .Select(p => SpokenText.Name(p.Name)));

        var yourShips = Latest(records
            .Where(r => r.At?.Ship is not null)
            .Select(r => (SpokenText.ShipName(r.At!.Ship), r.Time)));
        // The stop in effect at each record, so that a stop's last time is the last record while the player was there.
        var indexes = stores.Select(s => new PlaceIndex(s)).ToList();
        var stopAt = LedgerLegs.StopAt(records);
        var yourStops = Latest(records
            .Select(r => (Stop: stopAt(r.Time), r.Time))
            .Where(s => s.Stop is not null)
            .Select(s => (indexes.Select(i => i.ForEntity(s.Stop)).FirstOrDefault(p => p is not null)?.Name, s.Time))
            .Where(stop => stop.Name is not null)
            .Select(stop => (SpokenText.Name(stop.Name), stop.Time)));

        return new NameSets(makers, universeShips, places, yourShips, yourStops);
    }

    /// <summary>The universe's candidate's names: a place, then a ship, in turn, so that its cut keeps both.</summary>
    public IEnumerable<string> Universe => Interleave(Places, Ships);

    /// <summary>The player's candidate's names: a ship, then a stop, in turn, so that its cut keeps both.</summary>
    public IEnumerable<string> Yours => Interleave(YourShips, YourStops);

    /// <summary>The counts alone, so that sets printed by mistake can't name the player's ships or stops.</summary>
    public override string ToString() =>
        $"NameSets {{ Makers = {Makers.Count}, Ships = {Ships.Count}, Places = {Places.Count}, YourShips = {YourShips.Count}, YourStops = {YourStops.Count} }}";

    internal static IEnumerable<string> Interleave(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        for (var i = 0; i < Math.Max(first.Count, second.Count); i++)
        {
            if (i < first.Count)
            {
                yield return first[i];
            }

            if (i < second.Count)
            {
                yield return second[i];
            }
        }
    }

    private static List<string> Distinct(IEnumerable<string> names) =>
        [.. names.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Each name once, the one seen last first, then by name, so that the order is the same at every run.</summary>
    private static List<string> Latest(IEnumerable<(string Name, DateTimeOffset Time)> seen) =>
        [.. seen
            .Where(s => s.Name.Length > 0)
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key, Last: g.Max(s => s.Time)))
            .OrderByDescending(s => s.Last)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .Select(s => s.Name)];
}

/// <summary>
/// A clip of <c>voice measure-names</c> and what it says: a name of a source, or a phrase of the table. Its samples are
/// held in memory only (DATA-18).
/// </summary>
internal sealed record HearingClip(string Source, string? Name, string? Phrase, float[] Samples)
{
    /// <summary>Never the name, which may be the player's (DATA-19).</summary>
    public override string ToString() => $"HearingClip {{ Source = {Source} }}";
}

/// <summary>
/// <c>mags voice measure-names</c>: hears the same clips under each candidate prompt, and prints for each the names
/// heard as spelt, the commands still matched and the median time from the clip to the text, as counts and times only
/// (docs/voice-listening.md "Measuring the Names Heard", DATA-19).
/// </summary>
/// <param name="speech">Loads the speech model with its prompt given at each clip.</param>
internal sealed class NameHearing(Func<ISpeechTrial> speech, ISynthesisLoader voice, TimeProvider time, TextWriter output)
{
    /// <summary>The source of the app's own names, <see cref="PhraseTable.GameNames"/>.</summary>
    public const string ListSource = "the app's names";

    /// <summary>The source of every command clip the voice makes.</summary>
    public const string CommandSource = "synthesised";

    /// <summary>The source of every clip read from the developer's folder.</summary>
    public const string OwnSource = "your clips";

    /// <summary>
    /// The longest clip of the developer's, 15 seconds, the most the app records (DATA-14) and the model's encoder hears
    /// at its <c>audio_ctx</c>, so that a longer clip is left out rather than heard in part.
    /// </summary>
    public const int LongestClip = 15 * VoiceMeasure.SpeechRate;

    /// <summary>
    /// A question a player would ask about a name of each source, so that a name is heard inside a sentence, as in play.
    /// </summary>
    private static readonly (string Source, string Question)[] Questions =
    [
        (ListSource, "Tell me about {0}."),
        ("makers", "Which ships does {0} build?"),
        ("ships", "How much did the {0} make this week?"),
        ("places", "How far is it to {0}?"),
        ("your ships", "How much did the {0} make this week?"),
        ("your stops", "How far is it to {0}?"),
    ];

    /// <summary>
    /// Measures, and prints the candidates, the clips and one line a candidate. <paramref name="perSource"/> is the most
    /// names of a source said in clips, picked spread over its order. Exits 0 when it measured, and 1 when the speech
    /// model can't be loaded or there is no clip, as when the voice is missing and no folder was given.
    /// </summary>
    public int Run(NameSets names, IReadOnlyList<HearingClip> ownClips, int perSource, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(ownClips);
        ArgumentOutOfRangeException.ThrowIfLessThan(perSource, 1);

        ISpeechTrial trial;
        try
        {
            trial = speech();
        }
        catch (SpeechLoadException e)
        {
            output.WriteLine($"The speech-to-text can't be loaded: {e.Message}.");
            return 1;
        }

        using (trial)
        {
            var limit = trial.PromptLimit;
            PromptCandidate[] candidates =
            [
                PromptCandidate.Current(trial.Tokens),
                PromptCandidate.Cut("makers", names.Makers, trial.Tokens, limit),
                PromptCandidate.Cut("universe", names.Universe, trial.Tokens, limit),
                PromptCandidate.Cut("yours", names.Yours, trial.Tokens, limit),
            ];

            var (clips, spelled) = Synthesise(names, perSource, cancellation);
            clips.AddRange(ownClips);
            if (clips.Count == 0)
            {
                output.WriteLine("There is no clip to hear: place the voice's files, or give a folder of your own with --clips.");
                return 1;
            }

            PrintCandidates(candidates, limit);
            PrintClips(clips, spelled);
            foreach (var candidate in candidates)
            {
                Hear(trial, candidate, clips, cancellation);
            }

            return 0;
        }
    }

    /// <summary>The clips the voice makes: each phrase of the table, then each source's names in its question; and how many it would spell a word of out, which are left out.</summary>
    private (List<HearingClip> Clips, int Spelled) Synthesise(NameSets names, int perSource, CancellationToken cancellation)
    {
        ISpeechSynthesis synthesis;
        try
        {
            synthesis = voice.Load();
        }
        catch (SpeechLoadException e)
        {
            output.WriteLine($"The voice can't be loaded, so only your own clips are heard: {e.Message}.");
            return ([], 0);
        }

        using (synthesis)
        {
            var clips = new List<HearingClip>();
            var spelled = 0;
            var phrases = PhraseTable.Commands.Select(c => c.Phrase)
                .Concat(PhraseTable.Confirmations.Select(c => c.Phrase))
                .Concat(PhraseTable.AppPhrases.Select(c => c.Phrase));
            foreach (var phrase in phrases)
            {
                cancellation.ThrowIfCancellationRequested();
                if (Say(synthesis, string.Concat(char.ToUpperInvariant(phrase[0]).ToString(), phrase.AsSpan(1), ".")) is { } samples)
                {
                    clips.Add(new HearingClip(CommandSource, null, phrase, samples));
                }
                else
                {
                    spelled++;
                }
            }

            var sources = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                [ListSource] = PhraseTable.GameNames,
                ["makers"] = names.Makers,
                ["ships"] = names.Ships,
                ["places"] = names.Places,
                ["your ships"] = names.YourShips,
                ["your stops"] = names.YourStops,
            };
            foreach (var (source, question) in Questions)
            {
                foreach (var name in Spread(sources[source], perSource))
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (Say(synthesis, string.Format(CultureInfo.InvariantCulture, question, name)) is { } samples)
                    {
                        clips.Add(new HearingClip(source, name, null, samples));
                    }
                    else
                    {
                        spelled++;
                    }
                }
            }

            return (clips, spelled);
        }
    }

    /// <summary>
    /// The voice's samples of a text at the speech-to-text's rate, made ready as the app makes it ready; null when a
    /// word of it would be spelled out, since a name said letter by letter can't be heard as itself.
    /// </summary>
    private static float[]? Say(ISpeechSynthesis synthesis, string text)
    {
        var sentence = synthesis.Words.Prepare(SpokenText.ForVoice(text), out var spelled);
        if (spelled > 0)
        {
            return null;
        }

        var samples = new List<float>();
        synthesis.Speak(sentence, chunk =>
        {
            samples.AddRange(chunk);
            return true;
        });
        return VoiceMeasure.Resample(samples, synthesis.SampleRate, VoiceMeasure.SpeechRate);
    }

    /// <summary>At most <paramref name="most"/> of <paramref name="names"/>, spread evenly over their order.</summary>
    internal static IEnumerable<string> Spread(IReadOnlyList<string> names, int most)
    {
        if (names.Count <= most)
        {
            return names;
        }

        return Enumerable.Range(0, most).Select(i => names[(int)((long)i * names.Count / most)]);
    }

    private void Hear(ISpeechTrial trial, PromptCandidate candidate, List<HearingClip> clips, CancellationToken cancellation)
    {
        var heard = new Dictionary<string, (int Right, int Of)>(StringComparer.Ordinal);
        var matched = new Dictionary<string, (int Right, int Of)>(StringComparer.Ordinal);
        var times = new List<double>(clips.Count);
        foreach (var clip in clips)
        {
            cancellation.ThrowIfCancellationRequested();
            var start = time.GetTimestamp();
            string text;
            try
            {
                text = trial.Transcribe(clip.Samples, candidate.Prompt);
            }
            catch (InvalidOperationException)
            {
                // A clip the model fails on is heard as nothing, so that one clip never ends the run.
                text = string.Empty;
            }

            times.Add(time.GetElapsedTime(start).TotalMilliseconds);
            if (clip.Name is { } name)
            {
                Count(heard, clip.Source, HeardNames.Holds(text, name));
            }
            else if (clip.Phrase is { } phrase)
            {
                Count(matched, clip.Source, HeardNames.Phrase(text) == phrase);
            }
        }

        var line = string.Create(CultureInfo.InvariantCulture, $"{candidate.Name}: names heard as spelt: {Counts(heard)}; commands matched: {Counts(matched)}; clip to text median {VoiceMeasure.Median(times):F0} ms.");
        output.WriteLine(line);
    }

    private static void Count(Dictionary<string, (int Right, int Of)> counts, string source, bool right)
    {
        var (r, of) = counts.GetValueOrDefault(source);
        counts[source] = (r + (right ? 1 : 0), of + 1);
    }

    private static string Counts(Dictionary<string, (int Right, int Of)> counts) =>
        counts.Count == 0
            ? "none"
            : string.Join(", ", counts.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Key} {c.Value.Right} of {c.Value.Of}")));

    private void PrintCandidates(PromptCandidate[] candidates, int limit)
    {
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The model keeps at most {limit} tokens of a prompt. Each candidate is the app's prompt with names after its own, added in order while it fits:"));
        foreach (var candidate in candidates)
        {
            var over = candidate.Tokens > limit ? ", over the limit, so its start is cut" : string.Empty;
            output.WriteLine(ReferenceEquals(candidate, candidates[0])
                ? string.Create(CultureInfo.InvariantCulture, $"  {candidate.Name}: {candidate.Tokens} tokens, the app's {PhraseTable.GameNames.Count} names{over}.")
                : string.Create(CultureInfo.InvariantCulture, $"  {candidate.Name}: {candidate.Tokens} tokens, {candidate.Kept} of {candidate.Offered} names offered{over}."));
        }
    }

    private void PrintClips(IReadOnlyList<HearingClip> clips, int spelled)
    {
        var bySource = clips.GroupBy(c => (c.Source, IsName: c.Name is not null))
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key.Source} {g.Count()} {(g.Key.IsName ? "names" : "commands")}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Clips: {string.Join(", ", bySource)}; {spelled} with a word the voice would spell out, left out."));
    }

    /// <summary>
    /// The clips of a folder of the developer's: each <c>.wav</c>, 16 kHz mono 16-bit and up to 15 seconds, with a <c>.txt</c> of the same
    /// name beside it holding the words said, the name between square brackets for a name's clip ("how much did the
    /// [Cutlass Black] make"), or a phrase of the table for a command's. Null, with the reason printed, for a folder in a
    /// git working copy, so that no recording of a voice is kept in one (DEV-12), or one that can't be read. A clip whose
    /// text is neither, or whose files can't be read, is left out and counted.
    /// </summary>
    public static IReadOnlyList<HearingClip>? ReadOwn(string folder, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string[] waves;
        try
        {
            var full = Path.GetFullPath(folder);
            if (InWorkingCopy(full))
            {
                output.WriteLine("The clips' folder is in a git working copy: keep recordings of a voice outside it (DEV-12).");
                return null;
            }

            waves = Directory.GetFiles(full, "*.wav");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            output.WriteLine($"The clips' folder can't be read: {e.GetType().Name}.");
            return null;
        }

        Array.Sort(waves, StringComparer.OrdinalIgnoreCase);
        var clips = new List<HearingClip>();
        var left = 0;
        foreach (var wave in waves)
        {
            try
            {
                var samples = ClipFiles.ReadWave(File.ReadAllBytes(wave), VoiceMeasure.SpeechRate);
                var said = File.ReadAllLines(Path.ChangeExtension(wave, ".txt")).FirstOrDefault() ?? string.Empty;
                if (samples is { Length: > 0 and <= LongestClip } && OwnClip(said, samples) is { } clip)
                {
                    clips.Add(clip);
                    continue;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Counted below with the clips whose text is neither.
            }

            left++;
        }

        if (left > 0)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{left} of your clips left out: no 16 kHz mono 16-bit WAV of up to 15 seconds, no text beside it, or a text with no name in square brackets and no phrase."));
        }

        return clips;
    }

    /// <summary>A clip of the developer's from the words said: a name's when one is in square brackets, a command's when the words are a phrase.</summary>
    internal static HearingClip? OwnClip(string said, float[] samples)
    {
        ArgumentNullException.ThrowIfNull(said);
        var open = said.IndexOf('[', StringComparison.Ordinal);
        var close = open < 0 ? -1 : said.IndexOf(']', open + 1);
        if (close > open + 1)
        {
            var name = said[(open + 1)..close].Trim();
            return name.Length == 0 ? null : new HearingClip(OwnSource, name, null, samples);
        }

        return open < 0 && HeardNames.Phrase(said) is { } phrase ? new HearingClip(OwnSource, null, phrase, samples) : null;
    }

    /// <summary>Whether the folder or one above it holds <c>.git</c>, a folder or a worktree's file.</summary>
    internal static bool InWorkingCopy(string folder)
    {
        for (var directory = new DirectoryInfo(folder); directory is not null; directory = directory.Parent)
        {
            var git = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                return true;
            }
        }

        return false;
    }
}
