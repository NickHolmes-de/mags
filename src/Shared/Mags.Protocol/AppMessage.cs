using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A message the background app sends the UI (docs/app-pipe.md "The Messages"). A closed hierarchy, so that
/// a switch expression over it is checked for every case, and each case is named in the JSON by <c>type</c>, its name
/// in camelCase, so that a case a build does not know, or one of the UI's, is refused rather than misread.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Refused), "refused")]
[JsonDerivedType(typeof(SettingsState), "settingsState")]
[JsonDerivedType(typeof(AppState), "appState")]
[JsonDerivedType(typeof(OverlayState), "overlayState")]
[JsonDerivedType(typeof(OverlayHotkeyPressed), "overlayHotkeyPressed")]
[JsonDerivedType(typeof(CloseUi), "closeUi")]
[JsonDerivedType(typeof(SetupState), "setupState")]
[JsonDerivedType(typeof(ShowPage), "showPage")]
[JsonDerivedType(typeof(ShowSettingsBehind), "showSettingsBehind")]
[JsonDerivedType(typeof(GameFolderRefused), "gameFolderRefused")]
[JsonDerivedType(typeof(ActionStarted), "actionStarted")]
[JsonDerivedType(typeof(ActionProgress), "actionProgress")]
[JsonDerivedType(typeof(ActionEnded), "actionEnded")]
[JsonDerivedType(typeof(ActionRefused), "actionRefused")]
[JsonDerivedType(typeof(DownloadOffer), "downloadOffer")]
[JsonDerivedType(typeof(ButtonHeard), "buttonHeard")]
[JsonDerivedType(typeof(MuteKeys), "muteKeys")]
[JsonDerivedType(typeof(PlaybackDevices), "playbackDevices")]
[JsonDerivedType(typeof(Microphones), "microphones")]
[JsonDerivedType(typeof(GameDataState), "gameDataState")]
[JsonDerivedType(typeof(Phrases), "phrases")]
[JsonDerivedType(typeof(OverlayHotkeyState), "overlayHotkeyState")]
[JsonDerivedType(typeof(TelemetryState), "telemetryState")]
[JsonDerivedType(typeof(VoiceState), "voiceState")]
[JsonDerivedType(typeof(TelemetryAdded), "telemetryAdded")]
[JsonDerivedType(typeof(VoiceStage), "voiceStage")]
[JsonDerivedType(typeof(ConversationLine), "conversationLine")]
[JsonDerivedType(typeof(Conversation), "conversation")]
[JsonDerivedType(typeof(PanelsState), "panels")]
[JsonDerivedType(typeof(HydrogenReading), "hydrogenReading")]
[JsonDerivedType(typeof(TripFuelReading), "tripFuelReading")]
[JsonDerivedType(typeof(EarningsReading), "earningsReading")]
[JsonDerivedType(typeof(ShowReport), "showReport")]
[JsonDerivedType(typeof(ReportPeriods), "reportPeriods")]
[JsonDerivedType(typeof(ReportPage), "reportPage")]
[JsonDerivedType(typeof(UnplacedEntries), "unplacedEntries")]
[JsonDerivedType(typeof(MagsNotes), "notes")]
public closed record AppMessage
{
    /// <summary>
    /// Mags's notes on the player, oldest first, each his own words as the briefing sends them, at most
    /// <see cref="NoteBounds.MostNotes"/> of <see cref="NoteBounds.Longest"/> characters (docs/app-pipe.md "Mags's
    /// Notes"): in answer to <see cref="UiMessage.ListNotes"/>, with no <paramref name="Erasure"/>, and to each erase,
    /// with what became of it. The UI cleans each before it shows it (GAME-22). Never logged.
    /// </summary>
    public sealed record MagsNotes(IReadOnlyList<string> Kept, NoteErasure? Erasure) : AppMessage
    {
        /// <summary>Never the notes, so that a record printed by mistake can't put them in a log.</summary>
        public override string ToString() => $"MagsNotes {{ Kept = {Kept.Count}, Erasure = {Erasure} }}";
    }

    /// <summary>
    /// The UI is to open the report window, or bring it forward, as the tray's "Report" asks, and at its unplaced entries'
    /// page when <paramref name="Unplaced"/>, as "Label entries" asks (docs/report-window.md).
    /// </summary>
    public sealed record ShowReport(bool Unplaced) : AppMessage;

    /// <summary>
    /// The entries the rules can't place (docs/ledger-runs.md "The Question"), in answer to
    /// <see cref="UiMessage.ListUnplaced"/> and after each label written: each kind with its entries, the one with the
    /// most first, then the running costs of unknown kind by stop. A list that would pass the pipe's bound is cut at its
    /// last entries, and says how many it left out.
    /// </summary>
    /// <param name="Listing">
    /// The listing's number, counted up with each list sent, which a <see cref="UiMessage.SetLabel"/> names, so that an
    /// answer to a list since replaced is refused rather than given to what now has its ID (LOCAL-16).
    /// </param>
    /// <param name="LeftOut">How many entries and charges were cut to keep the message under the bound.</param>
    public sealed record UnplacedEntries(int Listing, IReadOnlyList<UnplacedKind> Kinds, IReadOnlyList<UnknownCharges> Stops, int LeftOut) : AppMessage;

    /// <summary>
    /// The months the report window offers besides all time, as <c>yyyy-MM</c>, newest first: each month with a run, a
    /// running cost or a loss. Sent before the pages, in answer to <see cref="UiMessage.AskReport"/>.
    /// </summary>
    public sealed record ReportPeriods(IReadOnlyList<string> Months) : AppMessage;

    /// <summary>
    /// One page of the report for one period (docs/report-window.md), in answer to
    /// <see cref="UiMessage.AskReport"/>: its notes and its tables, each figure worked out and worded by the app, as
    /// <c>mags report</c> prints them. A page that would pass the pipe's bound is cut at its last rows, and says how many
    /// it left out.
    /// </summary>
    /// <param name="Period">The period, <see cref="ReportPeriod.AllTime"/> or a month as <c>yyyy-MM</c>.</param>
    /// <param name="RowsLeftOut">How many rows were cut to keep the message under the bound; 0 for a whole page.</param>
    public sealed record ReportPage(string Period, ReportPageName Page, IReadOnlyList<string> Notes, IReadOnlyList<ReportTable> Tables, int RowsLeftOut) : AppMessage;

    /// <summary>
    /// The earnings panel's reading (docs/overlay.md "Earnings"): this session's aUEC per hour, rounded to 100 and below 0
    /// when the session is down, the open run started last, and the last run closed in this session, each null when it
    /// has none. Sent only while a UI is connected with the overlay on.
    /// </summary>
    public sealed record EarningsReading(long? RatePerHour, OpenRunReading? Open, LastRunReading? Last) : AppMessage
    {
        /// <summary>No figure at all.</summary>
        public static EarningsReading None { get; } = new(null, null, null);
    }

    /// <summary>
    /// The hydrogen panel's reading (docs/overlay.md "Hydrogen"): the whole <paramref name="Minutes"/> of hydrogen left at
    /// this burn, or null while there is no reading. Sent only while a UI is connected with the overlay on.
    /// </summary>
    public sealed record HydrogenReading(int? Minutes) : AppMessage;

    /// <summary>
    /// The trip fuel panel's reading (docs/overlay.md "Trip Fuel"): each kind of fuel the next leg usually takes, or null
    /// while the trip's check does not hold. Sent only while a UI is connected with the overlay on.
    /// </summary>
    public sealed record TripFuelReading(IReadOnlyList<TripFuelKind>? Kinds) : AppMessage;

    /// <summary>
    /// The overlay panels' entries as the settings hold them (docs/overlay.md "Placing a Panel"), at most one for each
    /// panel and each valid: sent as a UI connects, after each <see cref="UiMessage.SetPanel"/>, and as the settings read
    /// again hold others. A panel with no entry is at its default place and shown.
    /// </summary>
    public sealed record PanelsState(IReadOnlyList<PanelEntry> Entries) : AppMessage;

    /// <summary>
    /// The game's telemetry service and what the build offers, for the Status page (docs/app-ui.md "The Settings Window"):
    /// sent once a client connects, and again when either changes.
    /// </summary>
    /// <param name="Service">Whether the service is switched on or answers, as the setup check and the stream find it.</param>
    /// <param name="Offer">What the build offers, from the actions it listed in this game run and the check.</param>
    /// <param name="Missing">Whether a line of <c>user.cfg</c> or the variable is missing, so that "Switch on" is offered.</param>
    /// <param name="Unreadable">
    /// Whether <c>user.cfg</c> can't be read, so that the window says so and offers no "Switch on", which would fail
    /// reading the same file; never with <paramref name="Missing"/>.
    /// </param>
    /// <param name="SaysRestart">Whether the restart's words are said: quit the RSI Launcher fully, then start the game again.</param>
    public sealed record TelemetryState(TelemetryService Service, BuildOffer Offer, bool Missing, bool Unreadable, bool SaysRestart) : AppMessage;

    /// <summary>
    /// What "Switch on" added, sent to the window before its action's <see cref="ActionEnded"/>, so that the step says
    /// it: how many <paramref name="Lines"/> were appended to <c>user.cfg</c>, and whether the <paramref name="Variable"/>
    /// was set. No path or value crosses.
    /// </summary>
    public sealed record TelemetryAdded(int Lines, bool Variable) : AppMessage;

    /// <summary>
    /// Voice's state, for the Status page, as the tray's second line gives it: sent once a client connects, and again
    /// when it changes.
    /// </summary>
    /// <param name="Condition">Voice's state, with its notes while it is ready.</param>
    /// <param name="OffersTryAgain">Whether "Try voice again" is offered, as the tray's menu offers it.</param>
    public sealed record VoiceState(VoiceCondition Condition, bool OffersTryAgain) : AppMessage;

    /// <summary>
    /// The overlay's hotkey, for Key Bindings (ADR 0052): sent once a client connects, after
    /// each <see cref="UiMessage.SetOverlayHotkey"/>, and when the app lets one go since it, or a modifier it holds
    /// alone, is now bound in the game (GAME-19).
    /// </summary>
    /// <param name="Current">The hotkey the app holds; null when none is set.</param>
    /// <param name="Free">A combination the game's bindings leave free, which the page offers; null when none of the app's is free.</param>
    /// <param name="Refusal">Why the last one picked was not kept, or the one kept was let go; null when nothing was refused since.</param>
    /// <param name="BoundTo">
    /// The game's action, cleaned, for <see cref="HotkeyRefusal.BoundInGame"/> and
    /// <see cref="HotkeyRefusal.ModifierBoundInGame"/>; else null.
    /// </param>
    public sealed record OverlayHotkeyState(Hotkey? Current, Hotkey? Free, HotkeyRefusal? Refusal, string? BoundTo) : AppMessage;

    /// <summary>
    /// The fixed phrases whose action has no keyboard binding, for the Phrases page, as <c>voice check</c> works them
    /// out: sent when the page asks (<see cref="UiMessage.ListPhrases"/>), and again when the bindings it was worked out
    /// from change, as the game starts or ends.
    /// </summary>
    /// <param name="PlayersBindings">Whether they are the player's bindings, read while the game runs; false for the game's defaults.</param>
    /// <param name="Total">How many fixed phrases there are.</param>
    /// <param name="Unbound">Each phrase whose action has no keyboard binding, in the table's order.</param>
    public sealed record Phrases(bool PlayersBindings, int Total, IReadOnlyList<UnboundPhrase> Unbound) : AppMessage;

    /// <summary>
    /// The store of places' state, for the Game Data page, as the tray's note gives it: sent once a client connects,
    /// and again when it changes.
    /// </summary>
    /// <param name="Channel">The game's channel whose store is loaded, as <c>LIVE</c>; null before the app has loaded one.</param>
    /// <param name="StoreBuild">The build the store was made from, from its file's header; null with no store.</param>
    /// <param name="GameBuild">The build the game's <c>Game.log</c> named for the channel; null before the game has started.</param>
    /// <param name="NeedsUpdate">Whether the store is missing, refused or from another build, as the tray's note says.</param>
    public sealed record GameDataState(string? Channel, string? StoreBuild, string? GameBuild, bool NeedsUpdate) : AppMessage;

    /// <summary>
    /// The connected playback devices, in Windows' order, and the one <paramref name="Picked"/> to speak on, as
    /// <c>voice output</c> lists them. Sent once a client connects, and again when the list or the pick changes.
    /// </summary>
    /// <param name="Devices">The connected devices; null when Windows' devices can't be listed.</param>
    /// <param name="Picked">
    /// The ID of the device the settings name; null for Windows' default. One not in <paramref name="Devices"/> is
    /// missing, and Windows' default plays in its place until it is back.
    /// </param>
    public sealed record PlaybackDevices(IReadOnlyList<DeviceOption>? Devices, string? Picked) : AppMessage;

    /// <summary>
    /// The connected microphones, in Windows' order, and the one <paramref name="Picked"/> for push-to-talk. Sent once
    /// a client connects, and again when the list or the pick changes.
    /// </summary>
    /// <param name="Devices">The connected microphones; null when Windows' devices can't be listed.</param>
    /// <param name="Picked">
    /// The ID of the microphone the settings name; null for Windows' communications default. One not in
    /// <paramref name="Devices"/> is missing, and push-to-talk listens on the default until it is back.
    /// </param>
    public sealed record Microphones(IReadOnlyList<DeviceOption>? Devices, string? Picked) : AppMessage;

    /// <summary>
    /// An action of <paramref name="Kind"/> runs, with the <paramref name="Id"/> the app gave it, which a cancel names.
    /// Sent as it starts, and again to a window that connects while it runs.
    /// </summary>
    public sealed record ActionStarted(int Id, ActionKind Kind) : AppMessage;

    /// <summary>The action <paramref name="Id"/>'s latest progress, sent at most 4 times a second.</summary>
    public sealed record ActionProgress(int Id, ActionStep Step) : AppMessage;

    /// <summary>The action <paramref name="Id"/>, of <paramref name="Kind"/>, ended with <paramref name="Outcome"/>.</summary>
    public sealed record ActionEnded(int Id, ActionKind Kind, ActionOutcome Outcome) : AppMessage;

    /// <summary>An action of <paramref name="Kind"/> the window asked for was not started, for <paramref name="Reason"/>.</summary>
    public sealed record ActionRefused(ActionKind Kind, ActionRefusal Reason) : AppMessage;

    /// <summary>
    /// The downloads voice's files need, answering <see cref="UiMessage.OfferDownloads"/> (docs/voice.md "Setting Voice Up", CLOUD-12): each
    /// missing file's name, size and host, and the <paramref name="TotalBytes"/>, with the <paramref name="OfferId"/>
    /// the player's consent names. With none, every file is in place, unless <paramref name="KokoroByHand"/> says that
    /// Kokoro's files are missing on a PC that can't unpack them, so that they must be placed by hand.
    /// </summary>
    public sealed record DownloadOffer(int OfferId, IReadOnlyList<OfferedDownload> Downloads, long TotalBytes, bool KokoroByHand) : AppMessage;

    /// <summary>The app's answer to the UI's hello: the protocol's version it speaks.</summary>
    public sealed record Hello(int Version) : AppMessage;

    /// <summary>
    /// The last message before the app closes the connection: the <paramref name="Reason"/>, from a fixed set the UI
    /// puts into words, so that no text crosses the pipe, and the app's protocol <paramref name="Version"/>.
    /// </summary>
    public sealed record Refused(RefusalReason Reason, int Version) : AppMessage;

    /// <summary>
    /// The settings a window shows, as they were written, sent once a client connects and after each change, whoever
    /// made it, so that the window and the tray never disagree.
    /// </summary>
    /// <param name="Callouts">Whether the callouts play.</param>
    /// <param name="Debriefs">Whether the debriefs play.</param>
    /// <param name="StartWithWindows">Whether the app starts with Windows, as the tray's check mark shows it.</param>
    /// <param name="GameFolder">The game's folder set as the override, as written; null when none is.</param>
    /// <param name="GameFolderProblem">Why the folder set is not used (GAME-21); null when none is set or it is used.</param>
    /// <param name="PrivateButton">The private push-to-talk button's name, such as "Right Ctrl"; null when none is picked.</param>
    /// <param name="SharedButton">The shared push-to-talk button's name; null when none is picked.</param>
    /// <param name="Overlay">Whether the overlay's switch is on, as the tray's check mark shows it.</param>
    /// <param name="SilentMode">Whether the silent mode is on, so that nothing plays and what voice says is shown in the overlay.</param>
    /// <param name="VoiceHeld">
    /// Whether the speaking voice stays loaded though the silent mode is on, as after it was switched on while the app
    /// ran, so that the switch says its memory is freed at the next start.
    /// </param>
    /// <param name="Remarks">Whether Mags's remarks are switched on.</param>
    public sealed record SettingsState(
        bool Callouts,
        bool Debriefs,
        bool StartWithWindows,
        string? GameFolder,
        GameFolderProblem? GameFolderProblem,
        string? PrivateButton,
        string? SharedButton,
        bool Overlay,
        bool SilentMode = false,
        bool VoiceHeld = false,
        bool Remarks = true) : AppMessage;

    /// <summary>
    /// The press a pick took, sent to the window that asked before the pick's <see cref="ActionEnded"/>, so that the
    /// window names what it heard. The name is never logged (DATA-26).
    /// </summary>
    /// <param name="Mode">The mode whose button was picked.</param>
    /// <param name="Name">The button's name, such as "Right Ctrl", or a controller's button with its product name.</param>
    /// <param name="Refusal">Why it was not kept; null when it was.</param>
    /// <param name="BoundTo">The game's action the key is bound to, cleaned, when the game sees the press too; else null.</param>
    public sealed record ButtonHeard(ButtonMode Mode, string Name, ButtonRefusal? Refusal, string? BoundTo) : AppMessage;

    /// <summary>
    /// The voice chat's mute key, <paramref name="Current"/>, and the keys it may be, F13 to F24, each with what makes
    /// it unusable, as <c>voice mute-key</c> works it out. Sent once a client connects, and again when the key, the
    /// buttons or the game's bindings change what it holds.
    /// </summary>
    public sealed record MuteKeys(string Current, IReadOnlyList<MuteKeyOption> Keys) : AppMessage;

    /// <summary>
    /// The game's folder the player picked was not kept, for <paramref name="Problem"/>; sent after the
    /// <see cref="SettingsState"/> that answers the pick, so that the window says why the folder did not change.
    /// </summary>
    public sealed record GameFolderRefused(GameFolderProblem Problem) : AppMessage;

    /// <summary>
    /// The overlay's one reading so far, what the app is doing, sent once a client connects and at each change. It
    /// holds no value from the ledger.
    /// </summary>
    public sealed record AppState(AppActivity Activity) : AppMessage;

    /// <summary>
    /// The overlay's switch and the game it follows (docs/overlay.md "The Switch"): whether the switch is
    /// <paramref name="On"/>, and the game's <paramref name="ProcessId"/> while it runs and the switch is on, which the
    /// UI only compares with the foreground window's (GAME-14). Sent once a client connects, as the switch changes,
    /// and as the game starts and stops.
    /// </summary>
    public sealed record OverlayState(bool On, int? ProcessId) : AppMessage;

    /// <summary>A press of the overlay's hotkey, sent only while the switch is on and the game runs.</summary>
    public sealed record OverlayHotkeyPressed : AppMessage;

    /// <summary>
    /// The voice panel's passing stage, as it changes (docs/overlay.md "The Voice Panel"), sent only while a UI is
    /// connected with the overlay on. It is held in memory only and never logged (DATA-19).
    /// </summary>
    public sealed record VoiceStage(VoicePanelStage Stage) : AppMessage;

    /// <summary>
    /// A line of the conversation, sent as it is spoken or shown (docs/overlay.md "The Voice Panel"), only while a UI is
    /// connected with the overlay on: its <paramref name="Id"/>, counted up from 1 in each run of the app, its
    /// <paramref name="Kind"/>, the local <paramref name="Time"/> of day to the second, and its <paramref name="Text"/>,
    /// which the UI cleans before it shows it (GAME-22). It is held in memory only and never logged (DATA-19).
    /// </summary>
    public sealed record ConversationLine(int Id, ConversationKind Kind, TimeOnly Time, string Text) : AppMessage
    {
        /// <summary>Never the text, so that a record printed by mistake can't put it in a log.</summary>
        public override string ToString() => $"ConversationLine {{ Id = {Id}, Kind = {Kind} }}";
    }

    /// <summary>
    /// The whole history of the conversation, oldest first, as the background app holds it in memory (docs/overlay.md
    /// "The History"), in answer to <see cref="UiMessage.ListConversation"/>, so that the conversation panel can scroll
    /// back through it. It is bounded so that it fits one message, and is never logged (DATA-19).
    /// </summary>
    public sealed record Conversation(IReadOnlyList<ConversationLine> Lines) : AppMessage
    {
        /// <summary>Never the lines' text, so that a record printed by mistake can't put it in a log.</summary>
        public override string ToString() => $"Conversation {{ Lines = {Lines.Count} }}";
    }

    /// <summary>
    /// The UI is to close its windows and end, as before an update is applied, so that no UI outlives the app it
    /// belongs to (docs/app-install.md "Updates").
    /// </summary>
    public sealed record CloseUi : AppMessage;

    /// <summary>
    /// The setup's state, which the overview shows (docs/app-pipe.md "The Settings"): whether the player has
    /// <paramref name="Seen"/> the first start's window, and whether each step is done, worked out by the app from what
    /// is in place, never from a flag. The chat's mute key has no state, since the app can't see whether the chat mutes. Sent
    /// once a client connects and again when one of its parts changes.
    /// </summary>
    /// <param name="GameTelemetry">Whether the setup check finds nothing missing, the actions' line included, even while the service answers.</param>
    /// <param name="VoiceFiles">Whether the speech model's and the speaking voice's files are in place.</param>
    /// <param name="PushToTalk">Whether a push-to-talk button is picked.</param>
    /// <param name="Speaking">Whether every clip is made for the table and the voice.</param>
    /// <param name="AnthropicKey">Whether a key is set, as <c>key status</c> says it, without reading it.</param>
    /// <param name="GameData">Whether the store of places is there and matches the game's build, as far as it is known.</param>
    /// <param name="Overlay">Whether the overlay's hotkey is set.</param>
    public sealed record SetupState(bool Seen, bool GameTelemetry, bool VoiceFiles, bool PushToTalk, bool Speaking, bool AnthropicKey, bool GameData, bool Overlay) : AppMessage;

    /// <summary>
    /// The settings window is to show <paramref name="Page"/>, opened if it is not, at <paramref name="Section"/> when one
    /// is named, as a tray item asks while a UI is connected; a UI not connected is started with
    /// <see cref="Contract.PageArgument"/> and <see cref="Contract.SectionArgument"/> in its place.
    /// </summary>
    public sealed record ShowPage(SettingsPage Page, KeySection? Section = null) : AppMessage;

    /// <summary>
    /// The settings window is to open without being activated, or to stay where it is when it is open, as "Settings…"
    /// or a second start asks while the game has the focus and a UI is connected (GAME-20), in place of a start with
    /// <see cref="Contract.NoActivateArgument"/>, which a running UI never sees.
    /// </summary>
    public sealed record ShowSettingsBehind : AppMessage;
}

/// <summary>
/// What the background app is doing, as the tray's first line says it (docs/app.md "Its States"): a closed hierarchy,
/// so that a channel is carried only while recording.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Waiting), "waiting")]
[JsonDerivedType(typeof(Recording), "recording")]
[JsonDerivedType(typeof(LedgerProblem), "ledgerProblem")]
public closed record AppActivity
{
    /// <summary>The game is not running.</summary>
    public sealed record Waiting : AppActivity;

    /// <summary>The game is running, and the app records it, with the game's <paramref name="Channel"/> (<c>LIVE</c>,
    /// <c>PTU</c>), null when not known, and its <paramref name="Build"/> as <c>Game.log</c> named it, null until it has.</summary>
    public sealed record Recording(string? Channel, string? Build) : AppActivity;

    /// <summary>The ledger can't be written.</summary>
    public sealed record LedgerProblem : AppActivity;
}

/// <summary>
/// The app's messages' JSON, generated at build time so that no reflection is needed under NativeAOT. Every value a
/// case holds must be there, so that a message without one is no message, not one with its default.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(AppMessage))]
internal sealed partial class AppMessageJsonContext : JsonSerializerContext;
