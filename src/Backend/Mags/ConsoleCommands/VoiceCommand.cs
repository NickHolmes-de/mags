using System.CommandLine;
using System.Globalization;
using Mags.App;
using Mags.App.Native;
using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Keys;
using Mags.Ledger;
using Mags.Logging;
using Mags.Places;
using Mags.Store.Sqlite;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;
using Mags.Voice.Llm;
using Mags.Voice.Native;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;
using Mags.Voice.Speaking;

namespace Mags.ConsoleCommands;

/// <summary>
/// <c>Mags.exe voice pick|clear private|shared [--keep-open]</c>: picks a push-to-talk button with one
/// press, or forgets it (docs/voice-listening.md "Picking a Button"). The button's name is shown only here, never
/// logged. The choice takes effect at once in the running app, which sees the settings change. <c>voice mute-key</c>
/// sets up the chat's mute key (<see cref="MuteKeyCommand"/>). <c>voice clips</c> makes the prerecorded clips, <c>voice
/// test-speech</c> plays one and speaks a made-up answer (docs/voice-speaking.md "The Clips"), <c>voice measure</c>
/// measures the models (<see cref="VoiceMeasure"/>), <c>voice measure-names</c> the names the speech model hears
/// (<see cref="NameHearing"/>), and <c>voice lexicon-gaps</c> counts the words neither lexicon
/// holds (<see cref="LexiconGaps"/>).
/// </summary>
internal static class VoiceCommand
{
    public const string Name = "voice";

    /// <summary>How long the pick waits for a press.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public static Command Create()
    {
        var session = new ConsoleSession();
        var pickMode = ModeArgument();
        var pick = new Command("pick", "Pick a push-to-talk button: press the key or the controller's button within 10 seconds.")
        {
            pickMode,
            session.KeepOpen,
        };
        pick.SetAction((parse, cancellation) => session.RunAsync(parse, async () =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            using var rawInput = new RawInputReader(log);
            return await PickAsync(
                Mode(parse.GetValue(pickMode)!),
                new RawInputButtons(rawInput, log),
                ConsoleSession.Settings(log),
                PlayerBindings(log),
                Console.In,
                Console.Out,
                cancellation);
        }));

        var clearMode = ModeArgument();
        var clear = new Command("clear", "Forget a push-to-talk button.")
        {
            clearMode,
            session.KeepOpen,
        };
        clear.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            return Task.FromResult(Clear(Mode(parse.GetValue(clearMode)!), ConsoleSession.Settings(log), Console.Out));
        }));

        var check = new Command("check", "List the fixed phrases whose action has no keyboard binding, so that you can bind them in the game.")
        {
            session.KeepOpen,
        };
        check.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            var (bindings, players) = BindingsNow(log);
            return Task.FromResult(Check(PhraseTable.Commands, bindings(), players, Console.Out));
        }));

        var clips = new Command("clips", "Make the prerecorded clips with the voice, in the app's folder.")
        {
            session.KeepOpen,
        };
        clips.SetAction((parse, _) => session.RunAsync(parse, () => Task.FromResult(MakeClipsNow())));

        var textOption = new Option<string?>("--text") { HelpName = "text", Description = "The text to speak in place of the made-up answer, such as names to hear said." };
        var testSpeech = new Command("test-speech", "Play a clip, then speak a made-up answer, as the background app would.")
        {
            textOption,
            session.KeepOpen,
        };
        testSpeech.SetAction((parse, _) => session.RunAsync(parse, () => Task.FromResult(TestSpeechNow(parse.GetValue(textOption)))));

        var clipOption = new Option<string?>("--clip") { HelpName = "file", Description = "A 16 kHz mono 16-bit WAV file of a command to recognise; without one, the voice speaks \"Deploy landing gear.\"" };
        var modelOption = new Option<string?>("--speech-model") { HelpName = "file", Description = "The speech model, when it is not in the app's folder; it is checked against its pin all the same." };
        var voiceOption = new Option<string?>("--voice-folder") { HelpName = "folder", Description = "The folder of Kokoro's files, when they are not in the app's folder; they are checked against their pins all the same." };
        var idleOption = new Option<int>("--idle-seconds") { Description = "How long each idle period is measured.", DefaultValueFactory = _ => 10 };
        var repeatsOption = new Option<int>("--repeats") { Description = "How many times the clip is recognised and the sentence spoken.", DefaultValueFactory = _ => 5 };
        var measure = new Command("measure", "Load voice's models in this process, and measure their working set, CPU and times (docs/app-measuring.md \"Measuring\").")
        {
            clipOption,
            modelOption,
            voiceOption,
            idleOption,
            repeatsOption,
            session.KeepOpen,
        };
        measure.SetAction((parse, _) => session.RunAsync(parse, () => Task.FromResult(Measure(
            parse.GetValue(clipOption),
            parse.GetValue(modelOption),
            parse.GetValue(voiceOption),
            TimeSpan.FromSeconds(Math.Clamp(parse.GetValue(idleOption), 1, 600)),
            Math.Clamp(parse.GetValue(repeatsOption), 1, 50)))));

        var clipsOption = new Option<string?>("--clips") { HelpName = "folder", Description = "A folder of your own clips, outside any git working copy: each a 16 kHz mono 16-bit WAV file with a .txt beside it of the words said, the name in square brackets, or a phrase." };
        var namesOption = new Option<int>("--names") { Description = "The most names of each source said in the voice's clips, from 1 to 100.", DefaultValueFactory = _ => 15 };
        namesOption.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is < 1 or > 100)
            {
                result.AddError("--names must be from 1 to 100.");
            }
        });
        var measureNames = new Command("measure-names", "Hear the same clips under each candidate prompt of names, and count the names heard as spelt and the commands still matched (docs/voice-listening.md \"Measuring the Names Heard\").")
        {
            clipsOption,
            namesOption,
            modelOption,
            voiceOption,
            session.KeepOpen,
        };
        measureNames.SetAction((parse, cancellation) => session.RunAsync(parse, () => MeasureNamesAsync(
            parse.GetValue(clipsOption),
            parse.GetValue(namesOption),
            parse.GetValue(modelOption),
            parse.GetValue(voiceOption),
            cancellation)));

        var sendOption = new Option<bool>("--send") { Description = "Send the mute key once, 5 seconds from now, so that the voice chat can record it." };
        var testOption = new Option<bool>("--test") { Description = "Hold the mute key for 5 seconds, so that the voice chat's mute icon shows it works." };
        var muteKey = new Command("mute-key", "Check the voice chat's mute key against the game's bindings and offer a free one, or send or hold it to set the chat up.")
        {
            sendOption,
            testOption,
            session.KeepOpen,
        };
        muteKey.SetAction((parse, cancellation) => session.RunAsync(parse, async () =>
        {
            using var log = ConsoleSession.Log(Console.Error);

            // Ctrl+C is handled here, not by ending the process, so that a key held for --test goes up first.
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            using var ctrlC = CtrlC.OnConsole(stop);
            return await MuteKeyCommand.RunAsync(
                ConsoleSession.Settings(log),
                PlayerBindings(log),
                new WindowsGameKeyboard(),
                (time, token) => Task.Delay(time, token),
                parse.GetValue(sendOption),
                parse.GetValue(testOption),
                Console.In,
                Console.Out,
                stop.Token);
        }));

        var setOption = new Option<string>("--set") { HelpName = "file", Description = "A measuring set: tests/Mags.Tests/Voice/llm-measure-set.txt, or llm-universe-set.txt, llm-log-set.txt, llm-character-set.txt or llm-moments-set.txt beside it.", Required = true };
        var thinkingOption = new Option<string>("--thinking") { HelpName = "off|low", Description = "off, as the app sends its requests, or low for adaptive thinking at low effort, to compare the two. The app's own setting doesn't change.", DefaultValueFactory = _ => "off" };
        thinkingOption.AcceptOnlyFromAmong("off", "low");
        var llmModelOption = new Option<string>("--model") { HelpName = "haiku|sonnet", Description = "haiku, the model the app sends an exchange to, or sonnet, the larger, to compare the two: a set costs a few cents on haiku and a dollar or two on sonnet. The app's own model doesn't change.", DefaultValueFactory = _ => "haiku" };
        llmModelOption.AcceptOnlyFromAmong("haiku", "sonnet");
        var answersOption = new Option<bool>("--answers") { Description = "Print each question's answer below its line. The answers are of the made-up store, and are shown here only." };
        var measureLlm = new Command("measure-llm", "Run the made-up commands and questions against the real API with your key and a made-up store of the ledger, the places and the readings, and print how many came out right (docs/voice-llm-models.md \"The Models\"). Each costs a fraction of a cent, or a few cents with --model sonnet.")
        {
            setOption,
            thinkingOption,
            llmModelOption,
            answersOption,
            session.KeepOpen,
        };
        measureLlm.SetAction((parse, cancellation) => session.RunAsync(parse, () => MeasureLlmAsync(
            parse.GetValue(setOption)!,
            parse.GetValue(thinkingOption) == "low" ? LlmThinking.AdaptiveLow : LlmThinking.Off,
            parse.GetValue(answersOption),
            parse.GetValue(llmModelOption) == "sonnet" ? LlmModels.Sonnet : LlmModels.Exchange,
            cancellation)));

        var deviceArgument = new Argument<string?>("device") { Description = "The number of a device in the list, or \"default\" for Windows' default. Without one, the devices are listed.", Arity = ArgumentArity.ZeroOrOne };
        var playback = new Command("output", "List the playback devices, or pick the one the app speaks on, such as a virtual mixer's input that feeds the voice chat.")
        {
            deviceArgument,
            session.KeepOpen,
        };
        playback.SetAction((parse, _) => session.RunAsync(parse, () =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            if (AudioDevices.Playback() is not { } devices)
            {
                Console.Out.WriteLine("Windows' playback devices can't be listed.");
                return Task.FromResult(1);
            }

            return Task.FromResult(Output(devices, parse.GetValue(deviceArgument), ConsoleSession.Settings(log), Console.Out));
        }));

        var listOption = new Option<bool>("--list") { Description = "Print the words too, one a line, by source. They are shown here only, never written to a file or the log." };
        var lexiconGaps = new Command("lexicon-gaps", "Count the words of the names the app can speak that neither lexicon holds, by source.")
        {
            listOption,
            session.KeepOpen,
        };
        lexiconGaps.SetAction((parse, cancellation) => session.RunAsync(parse, () => LexiconGaps.RunNowAsync(parse.GetValue(listOption), cancellation)));

        return new Command(Name, "Pick or forget the push-to-talk buttons, set up the chat's mute key, pick where the app speaks, and make, test and measure what the app hears and says.") { pick, clear, check, muteKey, playback, clips, testSpeech, measure, measureNames, measureLlm, lexiconGaps };
    }

    /// <summary>
    /// Without <paramref name="choice"/>, lists the devices, numbered, marking Windows' default and the one the app
    /// speaks on. With a number, keeps that device's ID as the playback device; with <c>default</c>, forgets it
    /// (docs/voice-speaking.md "Where the App Speaks"). The names are shown only here, never logged. Exits 0, or 1 for
    /// a choice that is not in the list or settings that can't be written.
    /// </summary>
    internal static int Output(IReadOnlyList<AudioDevice> devices, string? choice, SettingsStore store, TextWriter output)
    {
        if (choice is null)
        {
            var picked = store.Load().PlaybackDevice;
            output.WriteLine("The playback devices:");
            for (var i = 0; i < devices.Count; i++)
            {
                var device = devices[i];
                var notes = new List<string>(2);
                if (device.IsDefault)
                {
                    notes.Add("Windows' default");
                }

                if (device.Id == picked)
                {
                    notes.Add("the app speaks here");
                }

                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {i + 1}. {device.Name}{(notes.Count == 0 ? string.Empty : $" ({string.Join(", ", notes)})")}"));
            }

            output.WriteLine(picked is null
                ? "The app speaks on Windows' default. Pick another with \"mags voice output <number>\"."
                : devices.Any(device => device.Id == picked)
                    ? "Go back to Windows' default with \"mags voice output default\"."
                    : "The picked device is not connected, so the app speaks on Windows' default until it is.");
            return 0;
        }

        string? id;
        string name;
        if (choice.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            id = null;
            name = "Windows' default";
        }
        else if (int.TryParse(choice, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= devices.Count)
        {
            id = devices[number - 1].Id;
            name = devices[number - 1].Name;
        }
        else
        {
            output.WriteLine($"\"{choice}\" is not a number in the list or \"default\". List them with \"mags voice output\".");
            return 1;
        }

        if (store.Update(settings => settings with { PlaybackDevice = id }) is null)
        {
            output.WriteLine("The settings can't be written, so nothing changed.");
            return 1;
        }

        output.WriteLine($"The app speaks on {name}. It takes effect at once, in the app and in \"voice test-speech\".");
        return 0;
    }

    /// <summary>
    /// Runs <see cref="LlmMeasure"/> on the set's file with the player's key. Exits 0 when it ran, 1 without a key or
    /// when the set can't be read or holds a question that needs a query and says not what its answer must hold.
    /// </summary>
    private static async Task<int> MeasureLlmAsync(string setFile, LlmThinking thinking, bool printAnswers, string model, CancellationToken cancellation)
    {
        IReadOnlyList<MeasuredUtterance> set;
        IReadOnlyList<MeasuredMoment>? moments = null;
        try
        {
            var lines = File.ReadAllLines(Path.GetFullPath(setFile));
            if (MomentMeasure.IsMomentSet(lines))
            {
                moments = MomentMeasure.ReadSet(lines);
                set = [];
            }
            else
            {
                set = LlmMeasure.ReadSet(lines);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            Console.Out.WriteLine($"The set can't be read: {(e is FormatException ? e.Message : e.GetType().Name)}.");
            return 1;
        }

        if (moments is not null)
        {
            return await MeasureMomentsAsync(moments, thinking, printAnswers, model, cancellation);
        }

        // An answer through query is checked only against what its line expects: with nothing, any figure would pass.
        if (set.Any(u => !u.IsCommand && u.Expected.Contains(LlmTools.Query) && u.ExpectedWords.Count == 0))
        {
            Console.Out.WriteLine("A line answered through query has no expects column.");
            return 1;
        }

        if (set.Count > ExchangeBudget.Most)
        {
            Console.Out.WriteLine($"The set holds {set.Count} utterances, more than the {ExchangeBudget.Most} exchanges an hour allows.");
            return 1;
        }

        var keys = new CredentialKeyStore();
        if (!keys.Has(ApiKeys.Anthropic))
        {
            Console.Out.WriteLine("No Anthropic key is set: set one with \"mags key set anthropic\".");
            return 1;
        }

        using var client = new MessagesClient();
        await new LlmMeasure(client, keys, TimeProvider.System, Console.Out, thinking, printAnswers, model).RunAsync(set, cancellation);
        return 0;
    }

    /// <summary>
    /// Runs <see cref="MomentMeasure"/> on a moments' set, with thinking off, as the app sends a moment
    /// (docs/voice-callouts.md "The Measure"). Exits 0, or 1 for thinking asked for, a set past the hour's moments or no key.
    /// </summary>
    private static async Task<int> MeasureMomentsAsync(IReadOnlyList<MeasuredMoment> set, LlmThinking thinking, bool printAnswers, string model, CancellationToken cancellation)
    {
        if (thinking != LlmThinking.Off)
        {
            Console.Out.WriteLine("A moments' set runs with thinking off, as the app sends a moment.");
            return 1;
        }

        // A moment makes its request only while Moments.Leave of the hour's exchanges remain.
        if (set.Count > ExchangeBudget.Most - Moments.Leave)
        {
            Console.Out.WriteLine($"The set holds {set.Count} moments, more than the {ExchangeBudget.Most - Moments.Leave} an hour allows.");
            return 1;
        }

        var keys = new CredentialKeyStore();
        if (!keys.Has(ApiKeys.Anthropic))
        {
            Console.Out.WriteLine("No Anthropic key is set: set one with \"mags key set anthropic\".");
            return 1;
        }

        using var client = new MessagesClient();
        await new MomentMeasure(client, keys, TimeProvider.System, Console.Out, printAnswers, model).RunAsync(set, cancellation);
        return 0;
    }

    /// <summary>Runs <see cref="VoiceMeasure"/> on the published DLLs and the player's models. Exits as it does, or 1 for a clip it can't read.</summary>
    private static int Measure(string? clipFile, string? model, string? voiceFolder, TimeSpan idle, int repeats)
    {
        float[]? clip = null;
        if (clipFile is not null)
        {
            try
            {
                clip = ClipFiles.ReadWave(File.ReadAllBytes(Path.GetFullPath(clipFile)), VoiceMeasure.SpeechRate);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Out.WriteLine($"The clip can't be read: {e.GetType().Name}.");
                return 1;
            }

            if (clip is null)
            {
                Console.Out.WriteLine("The clip is not a 16 kHz mono 16-bit WAV file.");
                return 1;
            }
        }

        var speech = new WhisperLoader(AppContext.BaseDirectory, model is null ? Path.Combine(AppFolder.Path, SpeechFiles.Model.Name) : Path.GetFullPath(model));
        var voice = voiceFolder is null ? Voice() : new SherpaLoader(AppContext.BaseDirectory, Path.GetFullPath(voiceFolder));
        return new VoiceMeasure(speech, voice, new CurrentProcessGauge(), TimeProvider.System, Thread.Sleep, Console.Out).Run(clip, idle, repeats);
    }

    /// <summary>
    /// Runs <see cref="NameHearing"/> on the published DLLs, the player's models, the universe's files and the ledger.
    /// A universe's file or a ledger that can't be read offers no names, with a note. Exits as it does, or 1 for a
    /// folder of clips it refuses.
    /// </summary>
    private static async Task<int> MeasureNamesAsync(string? clipsFolder, int perSource, string? model, string? voiceFolder, CancellationToken cancellation)
    {
        IReadOnlyList<HearingClip> own = [];
        if (clipsFolder is not null)
        {
            if (NameHearing.ReadOwn(clipsFolder, Console.Out) is not { } read)
            {
                return 1;
            }

            own = read;
        }

        var ships = new List<UniverseShip>();
        var stores = new List<PlaceStore>();
        foreach (var path in UniverseFile.Paths(AppFolder.Path))
        {
            try
            {
                ships.AddRange(UniverseFile.ReadShips(path));
                stores.Add(UniverseFile.Read(path));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or SqliteLoadException or SqliteException)
            {
                Console.Out.WriteLine($"The game's data can't be read: {e.GetType().Name}.");
            }
        }

        if (stores.Count == 0)
        {
            Console.Out.WriteLine($"No game data, so no maker, ship or place is offered: build it with \"mags {GameDataCommand.UpdateCommand}\".");
        }

        IReadOnlyList<LedgerRecord> records = [];
        try
        {
            records = (await LedgerFile.ReadAsync(Path.Combine(AppFolder.Path, LedgerFile.FileName), Task.Delay, cancellation)).Records;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Out.WriteLine($"The ledger can't be read, so none of your ships or stops is offered: {e.GetType().Name}.");
        }

        var speech = new WhisperLoader(AppContext.BaseDirectory, model is null ? Path.Combine(AppFolder.Path, SpeechFiles.Model.Name) : Path.GetFullPath(model));
        var voice = voiceFolder is null ? Voice() : new SherpaLoader(AppContext.BaseDirectory, Path.GetFullPath(voiceFolder));
        return new NameHearing(speech.LoadTrial, voice, TimeProvider.System, Console.Out).Run(NameSets.Gather(ships, stores, records), own, perSource, cancellation);
    }

    /// <summary>The made-up answer <c>test-speech</c> speaks: figures, a ship, a stop and the game's own words.</summary>
    internal const string TestAnswer = "Mining made 41,000 aUEC this month in 2.5 hours, 16,400 an hour, your 3rd best month. The Cutlass Black used 12% of its hydrogen from Everus Harbor to Lorville.";

    /// <summary>
    /// Makes every clip whose file is missing or whose words or voice changed, and keeps the rest. Exits 0 when the
    /// clips are made, and 1 when the voice can't be loaded or a file can't be written.
    /// </summary>
    internal static int MakeClips(ISynthesisLoader loader, ClipFiles files, TextWriter output)
    {
        ISpeechSynthesis voice;
        try
        {
            voice = loader.Load();
        }
        catch (SpeechLoadException e)
        {
            output.WriteLine($"The voice can't be loaded: {e.Message}.");
            return 1;
        }

        using (voice)
        {
            try
            {
                var made = files.Make(voice);
                output.WriteLine($"{made} clips made, {ClipTable.All.Count - made} kept.");
                return 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                output.WriteLine($"The clips can't be written: {e.GetType().Name}.");
                return 1;
            }
        }
    }

    /// <summary>
    /// Plays the clip "Say again.", then speaks <paramref name="text"/>, or <see cref="TestAnswer"/> without one,
    /// through the speaker as the background app does, and says which parts are missing. Exits 0 when both could play,
    /// and 1 when one could not.
    /// </summary>
    internal static int TestSpeech(Speaker speaker, TextWriter output, string? text = null)
    {
        speaker.Start();
        speaker.Say(new ClipSaying(ClipTable.SayAgain));
        speaker.Say(new TextSaying(string.IsNullOrWhiteSpace(text) ? TestAnswer : text));
        var quiet = speaker.WaitUntilQuiet(TimeSpan.FromSeconds(60));
        speaker.Dispose();
        if (speaker.ClipsMissing)
        {
            output.WriteLine("Clips are missing, so a system sound stood in: make them with \"mags voice clips\".");
        }

        if (speaker.VoiceMissing)
        {
            output.WriteLine($"The voice is missing, so the answer was not spoken: place Kokoro's files in \"{SynthesisFiles.FolderName}\" in the app's folder.");
        }

        if (!quiet)
        {
            output.WriteLine("The speech did not end within 60 seconds.");
        }

        return speaker.ClipsMissing || speaker.VoiceMissing || !quiet ? 1 : 0;
    }

    /// <summary>Makes the clips in the app's folder with the player's voice, as <c>voice clips</c> does.</summary>
    internal static int MakeClipsNow() => MakeClips(Voice(), Clips(), Console.Out);

    /// <summary>Plays the test speech on the PC's speakers, as <c>voice test-speech</c> does, with the text given or the made-up answer.</summary>
    internal static int TestSpeechNow(string? text = null)
    {
        using var log = ConsoleSession.Log(Console.Error);
        var speakers = new WasapiSpeakers(log);
        speakers.Use(ConsoleSession.Settings(log).Load().PlaybackDevice);
        using var speaker = new Speaker(speakers, Voice(), Clips(), _ => NativeMethods.Play(SystemSound.Warning), TimeProvider.System, log);
        return TestSpeech(speaker, Console.Out, text);
    }

    private static SherpaLoader Voice() => new(AppContext.BaseDirectory, Path.Combine(AppFolder.Path, SynthesisFiles.FolderName));

    private static ClipFiles Clips() => new(Path.Combine(AppFolder.Path, ClipFiles.FolderName));

    /// <summary>
    /// Waits for one press and keeps it as the mode's button. Refuses the other mode's button and the chat's mute key,
    /// and warns when the key is bound in the game. After the private button, offers the shared one. Exits 0 when a
    /// button was picked, and 1 when none was.
    /// </summary>
    internal static async Task<int> PickAsync(
        PushToTalkMode mode,
        IButtonPicker picker,
        SettingsStore store,
        Func<ActionBindings> bindings,
        TextReader input,
        TextWriter output,
        CancellationToken cancellation)
    {
        var exit = await PickOneAsync(mode, picker, store, bindings, output, cancellation);
        if (exit != 0 || mode != PushToTalkMode.Private)
        {
            return exit;
        }

        output.WriteLine();
        output.Write("Pick a shared push-to-talk button too, which leaves the voice chat open? [y/N] ");
        return input.ReadLine()?.Trim() is "y" or "Y" or "yes"
            ? await PickOneAsync(PushToTalkMode.Shared, picker, store, bindings, output, cancellation)
            : 0;
    }

    /// <summary>Forgets the mode's button. Exits 0, or 1 when the settings can't be written.</summary>
    internal static int Clear(PushToTalkMode mode, SettingsStore store, TextWriter output)
    {
        if (store.Update(settings => settings.WithButton(mode, null)) is null)
        {
            output.WriteLine("The settings can't be written.");
            return 1;
        }

        output.WriteLine($"The {Text(mode)} push-to-talk button is forgotten. It takes effect at once.");
        return 0;
    }

    private static async Task<int> PickOneAsync(
        PushToTalkMode mode,
        IButtonPicker picker,
        SettingsStore store,
        Func<ActionBindings> bindings,
        TextWriter output,
        CancellationToken cancellation)
    {
        output.WriteLine($"Press the {Text(mode)} push-to-talk button, a key or a game controller's button, within 10 seconds.");
        if (await picker.PickAsync(Wait, static () => true, cancellation) is not { } picked)
        {
            output.WriteLine("Nothing was pressed, so no button was picked.");
            return 1;
        }

        var settings = store.Load();
        if (settings.Buttons.Clash(mode, picked.Button, settings.MuteKey) is { } clash)
        {
            output.WriteLine(clash switch
            {
                OtherModesButton other => $"{picked.Name} is the {Text(other.Mode)} button already, so it can't be both. Pick another.",
                TheMuteKey => $"{picked.Name} is the voice chat's mute key, so it can't be a push-to-talk button. Pick another.",
            });
            return 1;
        }

        if (picked.Button is KeyButton key && GameKeys.BoundTo(bindings(), key.ScanCode, key.Extended) is { } bound)
        {
            output.WriteLine($"Note: {picked.Name} is bound in the game to {MuteKeyCommand.ActionName(bound)}, so the game sees the press too.");
        }

        if (store.Update(current => current.WithButton(mode, picked.Button)) is null)
        {
            output.WriteLine("The settings can't be written, so no button was picked.");
            return 1;
        }

        output.WriteLine($"{picked.Name} is the {Text(mode)} push-to-talk button. It takes effect at once.");
        return 0;
    }

    private static Argument<string> ModeArgument()
    {
        var mode = new Argument<string>("mode") { Description = "private, which mutes the voice chat while it is held, or shared, which leaves it open." };
        mode.AcceptOnlyFromAmong("private", "shared");
        return mode;
    }

    private static PushToTalkMode Mode(string text) => text == "shared" ? PushToTalkMode.Shared : PushToTalkMode.Private;

    private static string Text(PushToTalkMode mode) => mode == PushToTalkMode.Private ? "private" : "shared";

    /// <summary>
    /// Lists each fixed phrase whose action has no keyboard binding in <paramref name="bindings"/>, a phrase and its
    /// variants on one line, with where the game's key-bindings screen shows the action and its action map and name
    /// (docs/voice-commands.md "The Fixed Phrases"), as <see cref="PhraseList.Unbound"/> works them out for the Phrases
    /// page too. Says whether the bindings are the player's or the defaults. Exits 0 either way, since it is advice, not
    /// a failure.
    /// </summary>
    internal static int Check(IReadOnlyList<FixedPhrase> phrases, ActionBindings bindings, bool players, TextWriter output)
    {
        output.WriteLine(players
            ? "With your bindings, read while the game runs:"
            : "With the game's default bindings, since the game is not running; start it to check your own:");
        var unbound = PhraseList.Unbound(phrases, bindings).Select(phrase =>
        {
            var variants = phrase.Variants.Count == 0 ? string.Empty : $" ({string.Join(", ", phrase.Variants)})";
            var where = phrase.Category is null
                ? "not in the game's actions table"
                : $"{phrase.Category} > {phrase.ActionName}";
            return $"  {phrase.Phrase}{variants}: {where} [{phrase.ActionMap} / {phrase.Action}]";
        }).ToList();

        if (unbound.Count == 0)
        {
            output.WriteLine("Every fixed phrase's action has a key.");
            return 0;
        }

        output.WriteLine($"{unbound.Count} of {phrases.Count} fixed phrases do nothing until their action has a key. Bind each in the");
        output.WriteLine("game's Options, Keybindings, under the category and name shown:");
        foreach (var line in unbound)
        {
            output.WriteLine(line);
        }

        return 0;
    }

    /// <summary>
    /// The player's bindings while the game runs, from its folder or the setting's when Windows refuses its path
    /// (<see cref="ConsoleSession.RunningGameFolder"/>), and the defaults while it does not.
    /// </summary>
    private static Func<ActionBindings> PlayerBindings(AppLog log) => BindingsNow(log).Bindings;

    /// <summary>The bindings as <see cref="PlayerBindings"/> gives them, and whether they are the player's.</summary>
    private static (Func<ActionBindings> Bindings, bool Players) BindingsNow(AppLog log)
    {
        var install = ConsoleSession.RunningGameFolder(log);
        var store = new BindingStore(() => install, DefaultActions.All, log);
        return (() => store.Current, install is not null);
    }
}
