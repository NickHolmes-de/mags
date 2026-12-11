using System.Buffers.Binary;
using System.Text;
using Mags.Protocol;

namespace Mags.Tests.Protocol;

public sealed class PipeFramingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Each case of the app's messages, with its JSON.</summary>
    public static TheoryData<AppMessage, string> AppMessages() => new()
    {
        { new AppMessage.Hello(5), """{"type":"hello","version":5}""" },
        { new AppMessage.ShowReport(Unplaced: true), """{"type":"showReport","unplaced":true}""" },
        { new AppMessage.Refused(RefusalReason.VersionDiffers, 5), """{"type":"refused","reason":"versionDiffers","version":5}""" },
        { new AppMessage.Refused(RefusalReason.NoHelloInTime, 5), """{"type":"refused","reason":"noHelloInTime","version":5}""" },
        { new AppMessage.Refused(RefusalReason.FirstMessageNotHello, 5), """{"type":"refused","reason":"firstMessageNotHello","version":5}""" },
        { new AppMessage.Refused(RefusalReason.LengthOutsideBound, 5), """{"type":"refused","reason":"lengthOutsideBound","version":5}""" },
        { new AppMessage.Refused(RefusalReason.NotAMessage, 5), """{"type":"refused","reason":"notAMessage","version":5}""" },
        {
            new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false),
            """{"type":"settingsState","callouts":true,"debriefs":true,"startWithWindows":false,"gameFolder":null,"gameFolderProblem":null,"privateButton":null,"sharedButton":null,"overlay":false,"silentMode":false,"voiceHeld":false,"remarks":true}"""
        },
        {
            new AppMessage.SettingsState(Callouts: false, Debriefs: false, StartWithWindows: true, GameFolder: @"D:\Games\StarCitizen\LIVE", GameFolderProblem: GameFolderProblem.NotOnThisPc, PrivateButton: "Right Ctrl", SharedButton: "button 5 on a controller 1234:ABCD", Overlay: true, SilentMode: true, VoiceHeld: true, Remarks: false),
            """{"type":"settingsState","callouts":false,"debriefs":false,"startWithWindows":true,"gameFolder":"D:\\Games\\StarCitizen\\LIVE","gameFolderProblem":"notOnThisPc","privateButton":"Right Ctrl","sharedButton":"button 5 on a controller 1234:ABCD","overlay":true,"silentMode":true,"voiceHeld":true,"remarks":false}"""
        },
        { new AppMessage.GameFolderRefused(GameFolderProblem.NoChannelFolder), """{"type":"gameFolderRefused","problem":"noChannelFolder"}""" },
        { new AppMessage.AppState(new AppActivity.Waiting()), """{"type":"appState","activity":{"type":"waiting"}}""" },
        { new AppMessage.AppState(new AppActivity.Recording("LIVE", "4.10.0.12345")), """{"type":"appState","activity":{"type":"recording","channel":"LIVE","build":"4.10.0.12345"}}""" },
        { new AppMessage.AppState(new AppActivity.Recording(null, null)), """{"type":"appState","activity":{"type":"recording","channel":null,"build":null}}""" },
        { new AppMessage.TelemetryState(TelemetryService.On, new BuildOffer.NotKnown(), Missing: false, Unreadable: false, SaysRestart: true), """{"type":"telemetryState","service":"on","offer":{"type":"notKnown"},"missing":false,"unreadable":false,"saysRestart":true}""" },
        { new AppMessage.TelemetryState(TelemetryService.Answering, new BuildOffer.ReadingsAndCommands(112), Missing: false, Unreadable: false, SaysRestart: false), """{"type":"telemetryState","service":"answering","offer":{"type":"readingsAndCommands","actions":112},"missing":false,"unreadable":false,"saysRestart":false}""" },
        { new AppMessage.TelemetryState(TelemetryService.Off, new BuildOffer.CommandsOff(), Missing: true, Unreadable: false, SaysRestart: false), """{"type":"telemetryState","service":"off","offer":{"type":"commandsOff"},"missing":true,"unreadable":false,"saysRestart":false}""" },
        { new AppMessage.TelemetryState(TelemetryService.Off, new BuildOffer.NotKnown(), Missing: false, Unreadable: true, SaysRestart: false), """{"type":"telemetryState","service":"off","offer":{"type":"notKnown"},"missing":false,"unreadable":true,"saysRestart":false}""" },
        { new AppMessage.TelemetryAdded(Lines: 4, Variable: true), """{"type":"telemetryAdded","lines":4,"variable":true}""" },
        { new AppMessage.VoiceState(new VoiceCondition.Ready(AnswersOff.NoKey, ClipsMissing: true, VoiceMissing: false, MicrophoneMissing: true, Silent: true), OffersTryAgain: true), """{"type":"voiceState","condition":{"type":"ready","answersOff":"noKey","clipsMissing":true,"voiceMissing":false,"microphoneMissing":true,"silent":true},"offersTryAgain":true}""" },
        { new AppMessage.VoiceState(new VoiceCondition.MicrophoneDenied(), OffersTryAgain: false), """{"type":"voiceState","condition":{"type":"microphoneDenied"},"offersTryAgain":false}""" },
        { new AppMessage.AppState(new AppActivity.LedgerProblem()), """{"type":"appState","activity":{"type":"ledgerProblem"}}""" },
        { new AppMessage.OverlayState(On: true, ProcessId: 4242), """{"type":"overlayState","on":true,"processId":4242}""" },
        { new AppMessage.OverlayState(On: false, ProcessId: null), """{"type":"overlayState","on":false,"processId":null}""" },
        { new AppMessage.OverlayHotkeyPressed(), """{"type":"overlayHotkeyPressed"}""" },
        { new AppMessage.VoiceStage(new VoicePanelStage.Listening(ButtonMode.Private, ChatMuted.NotMuted)), """{"type":"voiceStage","stage":{"type":"listening","mode":"private","chatMuted":"notMuted"}}""" },
        { new AppMessage.VoiceStage(new VoicePanelStage.WaitingForAnswer()), """{"type":"voiceStage","stage":{"type":"waiting"}}""" },
        { new AppMessage.VoiceStage(new VoicePanelStage.Speaking()), """{"type":"voiceStage","stage":{"type":"speaking"}}""" },
        { new AppMessage.VoiceStage(new VoicePanelStage.Idle()), """{"type":"voiceStage","stage":{"type":"idle"}}""" },
        { new AppMessage.ConversationLine(7, ConversationKind.Callout, new TimeOnly(21, 5, 9), "Hydrogen for ten minutes at this burn."), """{"type":"conversationLine","id":7,"kind":"callout","time":"21:05:09","text":"Hydrogen for ten minutes at this burn."}""" },        { new AppMessage.CloseUi(), """{"type":"closeUi"}""" },
        {
            new AppMessage.SetupState(Seen: false, GameTelemetry: true, VoiceFiles: true, PushToTalk: false, Speaking: true, AnthropicKey: false, GameData: true, Overlay: false),
            """{"type":"setupState","seen":false,"gameTelemetry":true,"voiceFiles":true,"pushToTalk":false,"speaking":true,"anthropicKey":false,"gameData":true,"overlay":false}"""
        },
        { new AppMessage.ShowPage(SettingsPage.AnthropicKey), """{"type":"showPage","page":"anthropicKey","section":null}""" },
        { new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.ChatMuteKey), """{"type":"showPage","page":"keyBindings","section":"chatMuteKey"}""" },
        { new AppMessage.ShowSettingsBehind(), """{"type":"showSettingsBehind"}""" },
        { new AppMessage.ActionStarted(3, ActionKind.UpdateGameData), """{"type":"actionStarted","id":3,"kind":"updateGameData"}""" },
        { new AppMessage.ActionProgress(3, new ActionStep.Share(0.5)), """{"type":"actionProgress","id":3,"step":{"type":"share","value":0.5}}""" },
        { new AppMessage.ActionEnded(3, ActionKind.Downloads, ActionOutcome.Cancelled), """{"type":"actionEnded","id":3,"kind":"downloads","outcome":"cancelled"}""" },
        { new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.AnotherRuns), """{"type":"actionRefused","kind":"pickButton","reason":"anotherRuns"}""" },
        { new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent), """{"type":"actionRefused","kind":"downloads","reason":"offerNotCurrent"}""" },
        { new AppMessage.ActionEnded(4, ActionKind.Downloads, ActionOutcome.CheckFailed), """{"type":"actionEnded","id":4,"kind":"downloads","outcome":"checkFailed"}""" },
        { new AppMessage.ActionEnded(5, ActionKind.PickButton, ActionOutcome.NothingPressed), """{"type":"actionEnded","id":5,"kind":"pickButton","outcome":"nothingPressed"}""" },
        { new AppMessage.ActionEnded(5, ActionKind.PickButton, ActionOutcome.Refused), """{"type":"actionEnded","id":5,"kind":"pickButton","outcome":"refused"}""" },
        { new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.WindowNotInFront), """{"type":"actionRefused","kind":"pickButton","reason":"windowNotInFront"}""" },
        { new AppMessage.ButtonHeard(ButtonMode.Private, "Right Ctrl", null, "Toggle Mining Mode"), """{"type":"buttonHeard","mode":"private","name":"Right Ctrl","refusal":null,"boundTo":"Toggle Mining Mode"}""" },
        { new AppMessage.ButtonHeard(ButtonMode.Shared, "Right Ctrl", ButtonRefusal.OtherModesButton, null), """{"type":"buttonHeard","mode":"shared","name":"Right Ctrl","refusal":"otherModesButton","boundTo":null}""" },
        { new AppMessage.ButtonHeard(ButtonMode.Shared, "F13", ButtonRefusal.MuteKey, null), """{"type":"buttonHeard","mode":"shared","name":"F13","refusal":"muteKey","boundTo":null}""" },

        { new AppMessage.ActionEnded(6, ActionKind.TestMuteKey, ActionOutcome.SendRefused), """{"type":"actionEnded","id":6,"kind":"testMuteKey","outcome":"sendRefused"}""" },
        { new AppMessage.ActionRefused(ActionKind.SendMuteKey, ActionRefusal.MuteKeyUnusable), """{"type":"actionRefused","kind":"sendMuteKey","reason":"muteKeyUnusable"}""" },
        { new AppMessage.ActionRefused(ActionKind.MakeClips, ActionRefusal.VoiceNotLoaded), """{"type":"actionRefused","kind":"makeClips","reason":"voiceNotLoaded"}""" },
        { new AppMessage.ActionRefused(ActionKind.TestSpeech, ActionRefusal.SilentMode), """{"type":"actionRefused","kind":"testSpeech","reason":"silentMode"}""" },
        { new AppMessage.ActionEnded(7, ActionKind.TestSpeech, ActionOutcome.Done), """{"type":"actionEnded","id":7,"kind":"testSpeech","outcome":"done"}""" },
        { new AppMessage.ActionEnded(8, ActionKind.UpdateGameData, ActionOutcome.NoGameArchive), """{"type":"actionEnded","id":8,"kind":"updateGameData","outcome":"noGameArchive"}""" },
        { new AppMessage.ActionRefused(ActionKind.UpdateGameData, ActionRefusal.NoGameFolder), """{"type":"actionRefused","kind":"updateGameData","reason":"noGameFolder"}""" },
        { new AppMessage.ActionEnded(9, ActionKind.SwitchOnTelemetry, ActionOutcome.NotWritten), """{"type":"actionEnded","id":9,"kind":"switchOnTelemetry","outcome":"notWritten"}""" },
        { new AppMessage.GameDataState("LIVE", "13220821", null, NeedsUpdate: true), """{"type":"gameDataState","channel":"LIVE","storeBuild":"13220821","gameBuild":null,"needsUpdate":true}""" },
        {
            new AppMessage.OverlayHotkeyState(new Hotkey("o", Ctrl: true, Alt: true, Shift: false, Win: false), new Hotkey("f9", Ctrl: false, Alt: false, Shift: false, Win: false), HotkeyRefusal.BoundInGame, "Flight Ready"),
            """{"type":"overlayHotkeyState","current":{"key":"o","ctrl":true,"alt":true,"shift":false,"win":false},"free":{"key":"f9","ctrl":false,"alt":false,"shift":false,"win":false},"refusal":"boundInGame","boundTo":"Flight Ready"}"""
        },
        { new AppMessage.OverlayHotkeyState(null, null, HotkeyRefusal.TakenByAnotherProgram, null), """{"type":"overlayHotkeyState","current":null,"free":null,"refusal":"takenByAnotherProgram","boundTo":null}""" },
        { new AppMessage.ShowPage(SettingsPage.Notes), """{"type":"showPage","page":"notes","section":null}""" },
    };

    /// <summary>Each case of the UI's messages, with its JSON.</summary>
    public static TheoryData<UiMessage, string> UiMessages() => new()
    {
        { new UiMessage.Hello(5), """{"type":"hello","version":5}""" },
        { new UiMessage.SetCallouts(On: true), """{"type":"setCallouts","on":true}""" },
        { new UiMessage.SetupSeen(), """{"type":"setupSeen"}""" },
        { new UiMessage.AskReport("2026-11"), """{"type":"askReport","period":"2026-11"}""" },
        { new UiMessage.ListUnplaced(), """{"type":"listUnplaced"}""" },
        { new UiMessage.SetLabel(4, 2, LabelChoice.RefineryFee), """{"type":"setLabel","listing":4,"id":2,"choice":"refineryFee"}""" },
        { new UiMessage.SetStartWithWindows(On: true), """{"type":"setStartWithWindows","on":true}""" },
        { new UiMessage.SetGameFolder(@"D:\Games\StarCitizen\LIVE"), """{"type":"setGameFolder","folder":"D:\\Games\\StarCitizen\\LIVE"}""" },
        { new UiMessage.SetGameFolder(null), """{"type":"setGameFolder","folder":null}""" },
        { new UiMessage.CancelAction(3), """{"type":"cancelAction","id":3}""" },
        { new UiMessage.WindowClosed(), """{"type":"windowClosed"}""" },
        { new UiMessage.OfferDownloads(), """{"type":"offerDownloads"}""" },
        { new UiMessage.StartDownloads(2), """{"type":"startDownloads","offerId":2}""" },
        { new UiMessage.PickButton(ButtonMode.Private), """{"type":"pickButton","mode":"private"}""" },
        { new UiMessage.ClearButton(ButtonMode.Shared), """{"type":"clearButton","mode":"shared"}""" },
        { new UiMessage.SetMuteKey("f14"), """{"type":"setMuteKey","key":"f14"}""" },
        { new UiMessage.SendMuteKey(), """{"type":"sendMuteKey"}""" },
        { new UiMessage.TestMuteKey(), """{"type":"testMuteKey"}""" },
        { new UiMessage.SetDebriefs(On: false), """{"type":"setDebriefs","on":false}""" },
        { new UiMessage.SetRemarks(On: false), """{"type":"setRemarks","on":false}""" },
        { new UiMessage.SetSilentMode(On: true), """{"type":"setSilentMode","on":true}""" },
        { new UiMessage.ListConversation(), """{"type":"listConversation"}""" },
        { new UiMessage.AskTyped("what did mining make"), """{"type":"askTyped","text":"what did mining make"}""" },
        { new UiMessage.SetPlaybackDevice("{0.0.0.00000000}.{device}"), """{"type":"setPlaybackDevice","id":"{0.0.0.00000000}.{device}"}""" },
        { new UiMessage.SetPlaybackDevice(null), """{"type":"setPlaybackDevice","id":null}""" },
        { new UiMessage.SetMicrophone("{0.0.1.00000000}.{device}"), """{"type":"setMicrophone","id":"{0.0.1.00000000}.{device}"}""" },
        { new UiMessage.SetMicrophone(null), """{"type":"setMicrophone","id":null}""" },
        { new UiMessage.MakeClips(), """{"type":"makeClips"}""" },
        { new UiMessage.TestSpeech(), """{"type":"testSpeech"}""" },
        { new UiMessage.KeyChanged("anthropic"), """{"type":"keyChanged","service":"anthropic"}""" },
        { new UiMessage.UpdateGameData(), """{"type":"updateGameData"}""" },
        { new UiMessage.ListPhrases(), """{"type":"listPhrases"}""" },
        { new UiMessage.ListNotes(), """{"type":"listNotes"}""" },
        { new UiMessage.EraseNote(2, "Flies the Cutlass."), """{"type":"eraseNote","index":2,"note":"Flies the Cutlass."}""" },
        { new UiMessage.EraseAllNotes(), """{"type":"eraseAllNotes"}""" },
        { new UiMessage.SetOverlayHotkey(new Hotkey("1", Ctrl: false, Alt: false, Shift: false, Win: true)), """{"type":"setOverlayHotkey","hotkey":{"key":"1","ctrl":false,"alt":false,"shift":false,"win":true}}""" },
        { new UiMessage.SetOverlayHotkey(null), """{"type":"setOverlayHotkey","hotkey":null}""" },
        { new UiMessage.HotkeyOutcome(ModeOutcome.FrontNotTaken), """{"type":"hotkeyOutcome","outcome":"frontNotTaken"}""" },
        { new UiMessage.HotkeyOutcome(ModeOutcome.OverlayNotShown), """{"type":"hotkeyOutcome","outcome":"overlayNotShown"}""" },
        { new UiMessage.HotkeyOutcome(ModeOutcome.FrontNotWatched), """{"type":"hotkeyOutcome","outcome":"frontNotWatched"}""" },
        { new UiMessage.TryVoiceAgain(), """{"type":"tryVoiceAgain"}""" },
        { new UiMessage.SwitchOnTelemetry(), """{"type":"switchOnTelemetry"}""" },
        { new UiMessage.SetPanel(PanelName.Voice, Shown: false, PanelCorner.BottomRight, 0.25, 0.5), """{"type":"setPanel","panel":"voice","shown":false,"corner":"bottomRight","x":0.25,"y":0.5}""" },
    };

    [Fact]
    public async Task WriteAsync_PanelsState_WritesItsEntriesAndReadsThemBack()
    {
        using var stream = new MemoryStream();
        var entry = new PanelEntry(PanelName.Status, Shown: true, PanelCorner.TopRight, 0.1, 0);

        await PipeFraming.WriteAsync(stream, new AppMessage.PanelsState([entry]), Token);

        var bytes = stream.ToArray();
        Assert.Equal(
            """{"type":"panels","entries":[{"panel":"status","shown":true,"corner":"topRight","x":0.1,"y":0}]}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        stream.Position = 0;
        Assert.Equal([entry], Assert.IsType<AppMessage.PanelsState>(await PipeFraming.ReadAppMessageAsync(stream, Token)).Entries);
    }

    [Fact]
    public async Task WriteAsync_MagsNotes_WriteTheirJsonAndReadBack()
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, new AppMessage.MagsNotes(["Hates hauling.", "Flies the Cutlass."], null), Token);
        var listLength = stream.Length;
        await PipeFraming.WriteAsync(stream, new AppMessage.MagsNotes([], NoteErasure.NotWritten), Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal("""{"type":"notes","kept":["Hates hauling.","Flies the Cutlass."],"erasure":null}""", Encoding.UTF8.GetString(bytes, 4, (int)listLength - 4));
        Assert.Equal("""{"type":"notes","kept":[],"erasure":"notWritten"}""", Encoding.UTF8.GetString(bytes, (int)listLength + 4, bytes.Length - (int)listLength - 4));
        var listed = Assert.IsType<AppMessage.MagsNotes>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal(["Hates hauling.", "Flies the Cutlass."], listed.Kept);
        Assert.Null(listed.Erasure);
        var erased = Assert.IsType<AppMessage.MagsNotes>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Empty(erased.Kept);
        Assert.Equal(NoteErasure.NotWritten, erased.Erasure);
    }

    [Fact]
    public async Task WriteAsync_Readings_WriteTheirJsonAndReadBack()
    {
        var kind = new TripFuelKind(FuelName.Hydrogen, 3, 0.25, 0.5, 0.5, 0.25, TripVerdict.Enough);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, new AppMessage.HydrogenReading(12), Token);
        var hydrogenLength = stream.Length;
        await PipeFraming.WriteAsync(stream, new AppMessage.TripFuelReading([kind]), Token);
        await PipeFraming.WriteAsync(stream, new AppMessage.TripFuelReading(null), Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal("""{"type":"hydrogenReading","minutes":12}""", Encoding.UTF8.GetString(bytes, 4, (int)hydrogenLength - 4));
        Assert.Contains(
            """{"type":"tripFuelReading","kinds":[{"kind":"hydrogen","legs":3,"usualShare":0.25,"leftAfterUsual":0.5,"mostShare":0.5,"leftAfterMost":0.25,"verdict":"enough"}]}""",
            Encoding.UTF8.GetString(bytes),
            StringComparison.Ordinal);
        Assert.Equal(new AppMessage.HydrogenReading(12), await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal([kind], Assert.IsType<AppMessage.TripFuelReading>(await PipeFraming.ReadAppMessageAsync(stream, Token)).Kinds);
        Assert.Null(Assert.IsType<AppMessage.TripFuelReading>(await PipeFraming.ReadAppMessageAsync(stream, Token)).Kinds);
    }

    [Fact]
    public async Task WriteAsync_EarningsReading_WritesItsJsonAndReadsBack()
    {
        var reading = new AppMessage.EarningsReading(-3_400, new OpenRunReading(ActivityName.Trade, 12_400, 25), new LastRunReading(ActivityName.Mining, 48_200));
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, reading, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"earningsReading","ratePerHour":-3400,"open":{"activity":"trade","spent":12400,"minutes":25},"last":{"activity":"mining","profit":48200}}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        Assert.Equal(reading, await PipeFraming.ReadAppMessageAsync(stream, Token));
    }

    [Fact]
    public async Task WriteAsync_TheReportsMonthsAndAPage_WriteTheirJsonAndReadBack()
    {
        var months = new AppMessage.ReportPeriods(["2026-12", "2026-11"]);
        var page = new AppMessage.ReportPage("all", ReportPageName.RunningCosts, ["A note."], [new ReportTable("By ship", [["AEGS_Gladius", "1,200 aUEC"]])], 3);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, months, Token);
        var monthsLength = stream.Length;
        await PipeFraming.WriteAsync(stream, page, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal("""{"type":"reportPeriods","months":["2026-12","2026-11"]}""", Encoding.UTF8.GetString(bytes, 4, (int)monthsLength - 4));
        Assert.Equal(
            """{"type":"reportPage","period":"all","page":"runningCosts","notes":["A note."],"tables":[{"title":"By ship","rows":[["AEGS_Gladius","1,200 aUEC"]]}],"rowsLeftOut":3}""",
            Encoding.UTF8.GetString(bytes, (int)monthsLength + 4, bytes.Length - (int)monthsLength - 4));
        Assert.Equal(months.Months, Assert.IsType<AppMessage.ReportPeriods>(await PipeFraming.ReadAppMessageAsync(stream, Token)).Months);
        var read = Assert.IsType<AppMessage.ReportPage>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal((page.Period, page.Page, page.RowsLeftOut), (read.Period, read.Page, read.RowsLeftOut));
        Assert.Equal(page.Notes, read.Notes);
        Assert.Equal(["AEGS_Gladius", "1,200 aUEC"], Assert.Single(Assert.Single(read.Tables).Rows));
    }

    [Fact]
    public async Task WriteAsync_UnplacedEntries_WritesItsJsonAndReadsBack()
    {
        var list = new AppMessage.UnplacedEntries(
            3,
            [new UnplacedKind(0, Credit: false, "a debit, on foot", Count: 1, [new UnplacedEntry(1, "2026-01-01 12:01  -1,000 aUEC")])],
            [new UnknownCharges("Lorville, 2026-01-01 12:00, AEGS_Example", [new UnplacedEntry(2, "2026-01-01 12:01  -600 aUEC")])],
            0);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, list, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"unplacedEntries","listing":3,"kinds":[{"id":0,"credit":false,"words":"a debit, on foot","count":1,"entries":[{"id":1,"text":"2026-01-01 12:01  -1,000 aUEC"}]}],"stops":[{"words":"Lorville, 2026-01-01 12:00, AEGS_Example","charges":[{"id":2,"text":"2026-01-01 12:01  -600 aUEC"}]}],"leftOut":0}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        var read = Assert.IsType<AppMessage.UnplacedEntries>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal(list.Kinds[0].Entries, Assert.Single(read.Kinds).Entries);
        Assert.Equal(list.Stops[0].Charges, Assert.Single(read.Stops).Charges);
    }

    [Fact]
    public async Task WriteAsync_PlaybackDevices_WritesItsJsonAndReadsBack()
    {
        var devices = new AppMessage.PlaybackDevices([new DeviceOption("{a}", "Speakers", IsDefault: true), new DeviceOption("{b}", "Mixer input", IsDefault: false)], "{b}");
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, devices, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"playbackDevices","devices":[{"id":"{a}","name":"Speakers","isDefault":true},{"id":"{b}","name":"Mixer input","isDefault":false}],"picked":"{b}"}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        var read = Assert.IsType<AppMessage.PlaybackDevices>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal(devices.Devices, read.Devices);
        Assert.Equal("{b}", read.Picked);
    }

    [Fact]
    public async Task WriteAsync_Microphones_WritesItsJsonAndReadsBack()
    {
        var microphones = new AppMessage.Microphones([new DeviceOption("{a}", "Headset", IsDefault: true), new DeviceOption("{b}", "Desk microphone", IsDefault: false)], null);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, microphones, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"microphones","devices":[{"id":"{a}","name":"Headset","isDefault":true},{"id":"{b}","name":"Desk microphone","isDefault":false}],"picked":null}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        var read = Assert.IsType<AppMessage.Microphones>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal(microphones.Devices, read.Devices);
        Assert.Null(read.Picked);
    }

    [Fact]
    public async Task WriteAsync_PlaybackDevicesNotListed_WritesNull()
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, new AppMessage.PlaybackDevices(null, null), Token);
        var bytes = stream.ToArray();

        Assert.Equal("""{"type":"playbackDevices","devices":null,"picked":null}""", Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
    }

    [Fact]
    public async Task WriteAsync_DownloadOffer_WritesItsJsonAndReadsBack()
    {
        var offer = new AppMessage.DownloadOffer(2, [new OfferedDownload("ggml-base.en.bin", 147951465, "huggingface.co")], 147951465, KokoroByHand: true);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, offer, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"downloadOffer","offerId":2,"downloads":[{"name":"ggml-base.en.bin","bytes":147951465,"host":"huggingface.co"}],"totalBytes":147951465,"kokoroByHand":true}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        var read = Assert.IsType<AppMessage.DownloadOffer>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal(offer.Downloads, read.Downloads);
        Assert.Equal(offer with { Downloads = read.Downloads }, read);
    }

    [Fact]
    public async Task WriteAsync_MuteKeys_WritesItsJsonAndReadsBack()
    {
        var keys = new AppMessage.MuteKeys("f13", [new MuteKeyOption("f13", null, null, null), new MuteKeyOption("f14", MuteKeyRefusal.BoundInGame, "Flight Ready", null), new MuteKeyOption("f15", MuteKeyRefusal.PushToTalkButton, null, ButtonMode.Private)]);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, keys, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"muteKeys","current":"f13","keys":[{"key":"f13","refusal":null,"boundTo":null,"button":null},{"key":"f14","refusal":"boundInGame","boundTo":"Flight Ready","button":null},{"key":"f15","refusal":"pushToTalkButton","boundTo":null,"button":"private"}]}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        var read = Assert.IsType<AppMessage.MuteKeys>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal(keys.Keys, read.Keys);
        Assert.Equal(keys with { Keys = read.Keys }, read);
    }

    [Fact]
    public async Task WriteAsync_Phrases_WritesItsJsonAndReadsBack()
    {
        var phrases = new AppMessage.Phrases(
            PlayersBindings: true,
            19,
            [new UnboundPhrase("lights on", ["headlights on"], "Lights", "Headlights (Enable)", "lights_controller", "v_lights_on"), new UnboundPhrase("eject", [], null, null, "seat_general", "v_eject")]);
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, phrases, Token);
        var bytes = stream.ToArray();
        stream.Position = 0;

        Assert.Equal(
            """{"type":"phrases","playersBindings":true,"total":19,"unbound":[{"phrase":"lights on","variants":["headlights on"],"category":"Lights","actionName":"Headlights (Enable)","actionMap":"lights_controller","action":"v_lights_on"},{"phrase":"eject","variants":[],"category":null,"actionName":null,"actionMap":"seat_general","action":"v_eject"}]}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        var read = Assert.IsType<AppMessage.Phrases>(await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Equal((true, 19), (read.PlayersBindings, read.Total));
        Assert.Equal(["headlights on"], read.Unbound[0].Variants);
        Assert.Equal(phrases.Unbound[1] with { Variants = read.Unbound[1].Variants }, read.Unbound[1]);
    }

    [Fact]
    public async Task WriteAsync_Conversation_WritesItsLinesAndReadsThemBack()
    {
        using var stream = new MemoryStream();
        var line = new AppMessage.ConversationLine(3, ConversationKind.Typed, new TimeOnly(21, 5, 0), "what did mining make");

        await PipeFraming.WriteAsync(stream, new AppMessage.Conversation([line]), Token);

        var bytes = stream.ToArray();
        Assert.Equal(
            """{"type":"conversation","lines":[{"id":3,"kind":"typed","time":"21:05:00","text":"what did mining make"}]}""",
            Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        stream.Position = 0;
        Assert.Equal([line], Assert.IsType<AppMessage.Conversation>(await PipeFraming.ReadAppMessageAsync(stream, Token)).Lines);
    }

    [Theory]
    [MemberData(nameof(AppMessages))]
    public async Task WriteAsync_AppMessage_WritesItsJsonAndReadsBack(AppMessage message, string json)
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, message, Token);

        var bytes = stream.ToArray();
        Assert.Equal(json, Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        stream.Position = 0;
        Assert.Equal(message, await PipeFraming.ReadAppMessageAsync(stream, Token));
        Assert.Null(await PipeFraming.ReadAppMessageAsync(stream, Token));
    }

    [Theory]
    [MemberData(nameof(UiMessages))]
    public async Task WriteAsync_UiMessage_WritesItsJsonAndReadsBack(UiMessage message, string json)
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, message, Token);

        var bytes = stream.ToArray();
        Assert.Equal(json, Encoding.UTF8.GetString(bytes, 4, bytes.Length - 4));
        stream.Position = 0;
        Assert.Equal(message, await PipeFraming.ReadUiMessageAsync(stream, Token));
        Assert.Null(await PipeFraming.ReadUiMessageAsync(stream, Token));
    }

    [Fact]
    public async Task WriteAsync_WritesLengthThenJson()
    {
        using var stream = new MemoryStream();

        await PipeFraming.WriteAsync(stream, new UiMessage.Hello(1), Token);

        var bytes = stream.ToArray();
        Assert.Equal(bytes.Length - 4, BinaryPrimitives.ReadInt32LittleEndian(bytes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PipeFraming.MaxLength + 1)]
    public async Task ReadAsync_LengthOutsideTheBound_ThrowsWithItsReason(int length)
    {
        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, length);
        using var stream = new MemoryStream(prefix);

        var thrown = await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.ReadUiMessageAsync(stream, Token));

        Assert.Equal(RefusalReason.LengthOutsideBound, thrown.Reason);
    }

    [Theory]
    [InlineData("""{"type":"unknown"}""")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"type":"refused","reason":"aReasonNoBuildKnows","version":5}""")]
    [InlineData("""{"type":"refused","reason":0,"version":5}""")]
    [InlineData("""{"type":"refused","reason":"versionDiffers"}""")]
    [InlineData("""{"type":"hello"}""")]
    [InlineData("""{"type":"appState"}""")]
    [InlineData("""{"type":"appState","activity":{"type":"unknown"}}""")]
    [InlineData("null")]
    [InlineData("not json")]
    public async Task ReadAppMessageAsync_JsonNoMessage_ThrowsNotAMessage(string json)
    {
        using var stream = Frame(json);

        var thrown = await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.ReadAppMessageAsync(stream, Token));

        Assert.Equal(RefusalReason.NotAMessage, thrown.Reason);
    }

    [Fact]
    public async Task ReadAppMessageAsync_TheUisMessage_ThrowsNotAMessage()
    {
        using var stream = Frame("""{"type":"setCallouts","on":true}""");

        var thrown = await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.ReadAppMessageAsync(stream, Token));

        Assert.Equal(RefusalReason.NotAMessage, thrown.Reason);
    }

    [Theory]
    [InlineData("""{"type":"settingsState","callouts":true}""")]
    [InlineData("""{"type":"closeUi"}""")]
    [InlineData("""{"type":"refused","reason":"versionDiffers","version":5}""")]
    public async Task ReadUiMessageAsync_TheAppsMessage_ThrowsNotAMessage(string json)
    {
        using var stream = Frame(json);

        var thrown = await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.ReadUiMessageAsync(stream, Token));

        Assert.Equal(RefusalReason.NotAMessage, thrown.Reason);
    }

    [Fact]
    public async Task ReadAsync_PipeClosedWithinMessage_ThrowsEndOfStream()
    {
        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, 10);
        using var stream = new MemoryStream([.. prefix, 1, 2]);

        await Assert.ThrowsAsync<EndOfStreamException>(() => PipeFraming.ReadAppMessageAsync(stream, Token));
    }

    [Fact]
    public async Task WriteAsync_MessageOverTheBound_ThrowsAndWritesNothing()
    {
        using var stream = new MemoryStream();
        var message = new AppMessage.AppState(new AppActivity.Recording(new string('x', PipeFraming.MaxLength), null));

        var thrown = await Assert.ThrowsAsync<PipeProtocolException>(() => PipeFraming.WriteAsync(stream, message, Token));

        Assert.Equal(RefusalReason.LengthOutsideBound, thrown.Reason);
        Assert.Equal(0, stream.Length);
    }

    private static MemoryStream Frame(string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
        body.CopyTo(frame, 4);
        return new MemoryStream(frame);
    }
}
