using Mags.App;
using Mags.ConsoleCommands;
using Mags.Ledger;
using Mags.Places;
using Mags.Tests.Voice;
using Mags.Voice;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;
using Mags.Voice.Speaking;

namespace Mags.Tests.ConsoleCommands;

public sealed class NameHearingTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly PlaceStore Store = new("LIVE", "made-up", "0.0", "0", T0,
    [
        new("StarMapObject.A", "Zyx Port", PlaceKind.Station, null, true, null, [], ["OOC_Zyx_Port"]),
        new("StarMapObject.B", "Qwex", PlaceKind.Planet, null, true, null, [], ["OOC_Qwex"]),
        new("StarMapObject.C", "Hidden Moon", PlaceKind.Moon, null, false, null, [], []),
        new("StarMapObject.D", "Made-Up Outpost", PlaceKind.Outpost, null, true, null, [], ["OOC_Outpost"]),
        new("StarMapObject.E", "Abel", PlaceKind.Moon, null, true, null, [], []),
    ]);

    private readonly StringWriter _output = new();
    private readonly List<string> _events = [];

    public void Dispose() => _output.Dispose();

    [Fact]
    public void Gather_TheUniverse_MakersByShipsThenShipsAndPlacesInOrder()
    {
        UniverseShip[] ships = [new("Zeta", "Few Makes"), new("Alpha", "Many Makes"), new("Beta", "Many Makes"), new("Beta", "Many Makes"), new("Nameless", null)];

        var names = NameSets.Gather(ships, [Store], []);

        Assert.Equal(["Many Makes", "Few Makes"], names.Makers);
        Assert.Equal(["Alpha", "Beta", "Nameless", "Zeta"], names.Ships);
        Assert.Equal(["Qwex", "Abel", "Zyx Port"], names.Places);
    }

    [Fact]
    public void Gather_TheLedger_YourShipsAndStopsLastSeenFirst()
    {
        LedgerRecord[] records =
        [
            new() { Kind = LedgerKinds.Quantum, State = QuantumStates.Arrived, Time = T0, Session = T0, At = new LedgerContext { Ship = "DRAK_Cutlass_Black", Destination = "OOC_Qwex" } },
            new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(1), Session = T0, Value = 1, At = new LedgerContext { Ship = "AEGS_Gladius" } },
            new() { Kind = LedgerKinds.Quantum, State = QuantumStates.Arrived, Time = T0.AddMinutes(2), Session = T0, At = new LedgerContext { Ship = "DRAK_Cutlass_Black", Destination = "OOC_Zyx_Port" } },
            new() { Kind = LedgerKinds.Quantum, State = QuantumStates.Arrived, Time = T0.AddMinutes(3), Session = T0, At = new LedgerContext { Ship = "DRAK_Cutlass_Black", Destination = "OOC_Unknown" } },
        ];

        var names = NameSets.Gather([], [Store], records);

        Assert.Equal(["Cutlass Black", "Gladius"], names.YourShips);
        Assert.Equal(["Zyx Port", "Qwex"], names.YourStops);
        Assert.Equal(["Cutlass Black", "Zyx Port", "Gladius", "Qwex"], names.Yours);
        Assert.DoesNotContain("Cutlass", names.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Spread_MoreThanTheMost_PicksEvenlyOverTheOrder() =>
        Assert.Equal(["a", "c", "e"], NameHearing.Spread(["a", "b", "c", "d", "e", "f"], 3));

    [Fact]
    public void Spread_FewerThanTheMost_Every() =>
        Assert.Equal(["a", "b"], NameHearing.Spread(["a", "b"], 3));

    [Theory]
    [InlineData("How much did the [Cutlass Black] make?", "Cutlass Black", null)]
    [InlineData("gear down", null, "deploy landing gear")]
    [InlineData("confirm", null, "confirm")]
    public void OwnClip_ANameOrAPhrase_TheClip(string said, string? name, string? phrase)
    {
        var clip = NameHearing.OwnClip(said, []);

        Assert.Equal((NameHearing.OwnSource, name, phrase), (clip!.Source, clip.Name, clip.Phrase));
    }

    [Theory]
    [InlineData("How much did the Cutlass Black make?")]
    [InlineData("How much did the [] make?")]
    [InlineData("gear down and lights on")]
    [InlineData("How much did the [Cutlass Black make?")]
    public void OwnClip_Neither_Null(string said) => Assert.Null(NameHearing.OwnClip(said, []));

    [Fact]
    public void ReadOwn_AFolderInAWorkingCopy_Refused()
    {
        var clips = NameHearing.ReadOwn(AppContext.BaseDirectory, _output);

        Assert.Null(clips);
        Assert.Contains("git working copy", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReadOwn_AFolderOutsideAWorkingCopy_KeepsEachClipUpTo15sWithItsText()
    {
        var folder = Directory.CreateTempSubdirectory("clips-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "a.wav"), Wave(1_600));
            File.WriteAllText(Path.Combine(folder, "a.txt"), "How much did the [Cutlass Black] make?");
            File.WriteAllBytes(Path.Combine(folder, "b.wav"), Wave(0));
            File.WriteAllText(Path.Combine(folder, "b.txt"), "lights on");
            File.WriteAllBytes(Path.Combine(folder, "c.wav"), Wave(NameHearing.LongestClip + 1));
            File.WriteAllText(Path.Combine(folder, "c.txt"), "lights on");
            File.WriteAllBytes(Path.Combine(folder, "d.wav"), Wave(1_600));

            var clips = NameHearing.ReadOwn(folder, _output);

            Assert.Equal("Cutlass Black", Assert.Single(clips!).Name);
            Assert.Contains("3 of your clips left out", _output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ReadOwn_NoPath_Refused()
    {
        Assert.Null(NameHearing.ReadOwn(string.Empty, _output));
        Assert.Contains("can't be read", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_TheModelFailsOnAClip_HeardAsNothing()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };
        HearingClip[] own = [new(NameHearing.OwnSource, "Cutlass Black", null, [])];

        var exit = new NameHearing(() => new Trial(null), voice, TimeProvider.System, _output).Run(NameSets.Gather([], [], []), own, 15, TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        Assert.Contains("current: names heard as spelt: your clips 0 of 1;", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_Cancelled_Throws()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };
        HearingClip[] own = [new(NameHearing.OwnSource, "Cutlass Black", null, new float[16])];

        Assert.Throws<OperationCanceledException>(() => new NameHearing(() => new Trial(string.Empty), voice, TimeProvider.System, _output)
            .Run(NameSets.Gather([], [], []), own, 15, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Run_OwnClipsAlone_PrintsCountsAndNoName()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };
        var trial = new Trial("How much did the Cutlass Black make?");
        HearingClip[] own = [new(NameHearing.OwnSource, "Cutlass Black", null, new float[16]), new(NameHearing.OwnSource, null, "lights on", new float[16])];

        var exit = new NameHearing(() => trial, voice, TimeProvider.System, _output).Run(NameSets.Gather([], [], []), own, 15, TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        var text = _output.ToString();
        Assert.Contains("The model keeps at most 224 tokens", text, StringComparison.Ordinal);
        Assert.Contains("current: names heard as spelt: your clips 1 of 1; commands matched: your clips 0 of 1;", text, StringComparison.Ordinal);
        Assert.Contains("yours: names heard as spelt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Cutlass", text, StringComparison.Ordinal);
        Assert.Equal(8, trial.Clips);
        Assert.True(trial.Disposed);
    }

    [Fact]
    public void Run_TheVoice_SaysEachPhraseAndNameAndCountsThoseSpelledOut()
    {
        // Every word the voice may say but "zyx", so that the station's clip is left out as spelled out, as is
        // "Area18"'s, which the voice is given as "area18", a word the names' list doesn't split.
        var words = PhraseTable.Commands.Select(c => c.Phrase).Concat(PhraseTable.Confirmations.Select(c => c.Phrase)).Concat(PhraseTable.AppPhrases.Select(c => c.Phrase))
            .Concat(PhraseTable.GameNames)
            .Concat(["tell", "me", "about", "how", "far", "is", "it", "to", "qwex", "port", "abel", "eighteen"])
            .SelectMany(w => w.ToLowerInvariant().Split(' '));
        var voice = new FakeSynthesisLoader(new Lexicon(words), _events);
        var trial = new Trial("Lights on.");

        var exit = new NameHearing(() => trial, voice, TimeProvider.System, _output).Run(NameSets.Gather([], [Store], []), [], 15, TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        var text = _output.ToString();
        Assert.Contains("Clips: synthesised 25 commands, the app's names 14 names, places 2 names; 2 with a word the voice would spell out, left out.", text, StringComparison.Ordinal);
        Assert.Contains("commands matched: synthesised 1 of 25;", text, StringComparison.Ordinal);
        Assert.True(voice.Voice!.Disposed);
    }

    [Fact]
    public void Run_TheUniverse_HearsUnderThePromptChosenForTheApp()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };
        var trial = new Trial("Lights on.");
        var names = NameSets.Gather([new("Alpha", "Many Makes")], [Store], []);

        new NameHearing(() => trial, voice, TimeProvider.System, _output).Run(names, [new(NameHearing.OwnSource, null, "lights on", new float[16])], 15, TestContext.Current.CancellationToken);

        Assert.Contains(PhraseTable.PromptFor(names.Places, names.Ships, trial.Tokens, trial.PromptLimit), trial.Prompts);
        Assert.Contains(trial.Prompts, p => p.EndsWith("Qwex, Alpha, Abel, Zyx Port.", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_NoVoiceAndNoClips_Exits1()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };

        Assert.Equal(1, new NameHearing(() => new Trial(string.Empty), voice, TimeProvider.System, _output).Run(NameSets.Gather([], [], []), [], 15, TestContext.Current.CancellationToken));
        Assert.Contains("no clip to hear", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_SpeechMissing_Exits1()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events);

        Assert.Equal(1, new NameHearing(() => throw new SpeechLoadException(new SpeechModelMissing(), "ggml-base.en.bin is missing"), voice, TimeProvider.System, _output)
            .Run(NameSets.Gather([], [], []), [], 15, TestContext.Current.CancellationToken));
        Assert.Contains("The speech-to-text can't be loaded", _output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A 16 kHz mono 16-bit WAV file of silence.</summary>
    private static byte[] Wave(int samples)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(16_000);
        writer.Write(32_000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        writer.Write(new byte[samples * 2]);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>A speech-to-text that hears the same text in every clip, under any prompt, with a token four characters; with none, the model fails on every clip.</summary>
    private sealed class Trial(string? heard) : ISpeechTrial
    {
        public int Clips { get; private set; }

        public HashSet<string> Prompts { get; } = new(StringComparer.Ordinal);

        public bool Disposed { get; private set; }

        public int PromptLimit => 224;

        public int Tokens(string prompt) => prompt.Length / 4;

        public string Transcribe(ReadOnlySpan<float> samples, string prompt)
        {
            Clips++;
            Prompts.Add(prompt);
            return heard ?? throw new InvalidOperationException("whisper_full failed with -1");
        }

        public void Dispose() => Disposed = true;
    }
}
