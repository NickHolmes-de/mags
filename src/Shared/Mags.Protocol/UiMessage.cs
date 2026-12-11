using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A message the UI sends the background app (docs/app-pipe.md "The Messages"). A closed hierarchy, so that
/// a switch expression over it is checked for every case, and each case is named in the JSON by <c>type</c>, its name
/// in camelCase, so that a case a build does not know, or one of the app's, is refused rather than misread.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(SetCallouts), "setCallouts")]
[JsonDerivedType(typeof(SetupSeen), "setupSeen")]
[JsonDerivedType(typeof(SetStartWithWindows), "setStartWithWindows")]
[JsonDerivedType(typeof(SetOverlay), "setOverlay")]
[JsonDerivedType(typeof(SetGameFolder), "setGameFolder")]
[JsonDerivedType(typeof(CancelAction), "cancelAction")]
[JsonDerivedType(typeof(WindowClosed), "windowClosed")]
[JsonDerivedType(typeof(OfferDownloads), "offerDownloads")]
[JsonDerivedType(typeof(StartDownloads), "startDownloads")]
[JsonDerivedType(typeof(PickButton), "pickButton")]
[JsonDerivedType(typeof(ClearButton), "clearButton")]
[JsonDerivedType(typeof(SetMuteKey), "setMuteKey")]
[JsonDerivedType(typeof(SendMuteKey), "sendMuteKey")]
[JsonDerivedType(typeof(TestMuteKey), "testMuteKey")]
[JsonDerivedType(typeof(SetDebriefs), "setDebriefs")]
[JsonDerivedType(typeof(SetRemarks), "setRemarks")]
[JsonDerivedType(typeof(SetSilentMode), "setSilentMode")]
[JsonDerivedType(typeof(SetPlaybackDevice), "setPlaybackDevice")]
[JsonDerivedType(typeof(SetMicrophone), "setMicrophone")]
[JsonDerivedType(typeof(MakeClips), "makeClips")]
[JsonDerivedType(typeof(TestSpeech), "testSpeech")]
[JsonDerivedType(typeof(KeyChanged), "keyChanged")]
[JsonDerivedType(typeof(UpdateGameData), "updateGameData")]
[JsonDerivedType(typeof(ListPhrases), "listPhrases")]
[JsonDerivedType(typeof(SetOverlayHotkey), "setOverlayHotkey")]
[JsonDerivedType(typeof(TryVoiceAgain), "tryVoiceAgain")]
[JsonDerivedType(typeof(SwitchOnTelemetry), "switchOnTelemetry")]
[JsonDerivedType(typeof(ListConversation), "listConversation")]
[JsonDerivedType(typeof(AskTyped), "askTyped")]
[JsonDerivedType(typeof(SetPanel), "setPanel")]
[JsonDerivedType(typeof(AskReport), "askReport")]
[JsonDerivedType(typeof(ListUnplaced), "listUnplaced")]
[JsonDerivedType(typeof(SetLabel), "setLabel")]
[JsonDerivedType(typeof(HotkeyOutcome), "hotkeyOutcome")]
[JsonDerivedType(typeof(ListNotes), "listNotes")]
[JsonDerivedType(typeof(EraseNote), "eraseNote")]
[JsonDerivedType(typeof(EraseAllNotes), "eraseAllNotes")]
public closed record UiMessage
{
    /// <summary>
    /// The Notes page asks for Mags's notes on the player; the app answers with an <see cref="AppMessage.MagsNotes"/>
    /// (docs/app-pipe.md "Mags's Notes").
    /// </summary>
    public sealed record ListNotes : UiMessage;

    /// <summary>
    /// The player erased the note at <paramref name="Index"/>, counted from 0, oldest first, which the page showed as
    /// <paramref name="Note"/>. The app erases it only while the note there is still that one, so that a list since
    /// changed erases nothing it did not show, and refuses one outside <see cref="NoteBounds"/> (LOCAL-16). It answers
    /// with an <see cref="AppMessage.MagsNotes"/> either way. Never logged.
    /// </summary>
    public sealed record EraseNote(int Index, string Note) : UiMessage
    {
        /// <summary>Never the note, so that a record printed by mistake can't put it in a log.</summary>
        public override string ToString() => $"EraseNote {{ Index = {Index} }}";
    }

    /// <summary>
    /// The player erased every note, once confirmed on the page; the app answers with an <see cref="AppMessage.MagsNotes"/>.
    /// </summary>
    public sealed record EraseAllNotes : UiMessage;

    /// <summary>
    /// What a press of the overlay's hotkey did in the UI, sent after each <see cref="AppMessage.OverlayHotkeyPressed"/>
    /// so that the app logs it, since the UI keeps no log (docs/app-pipe.md "The Overlay").
    /// </summary>
    public sealed record HotkeyOutcome(ModeOutcome Outcome) : UiMessage;

    /// <summary>
    /// The report window asks for the report over one period (docs/report-window.md):
    /// <see cref="ReportPeriod.AllTime"/>, or a month as <c>yyyy-MM</c>. The app answers with an
    /// <see cref="AppMessage.ReportPeriods"/> and an <see cref="AppMessage.ReportPage"/> for each page; a period not
    /// well formed is refused (LOCAL-16), and a month with no figure gives pages with nothing in them.
    /// </summary>
    public sealed record AskReport(string Period) : UiMessage;

    /// <summary>
    /// The report window asks for the entries the rules can't place; the app answers with an
    /// <see cref="AppMessage.UnplacedEntries"/> (docs/report-window.md).
    /// </summary>
    public sealed record ListUnplaced : UiMessage;

    /// <summary>
    /// The player answered what a kind, an entry or a charge of the listing <paramref name="Listing"/> is. The app takes
    /// it only when the listing is the last it sent, the ID one of it and the choice one offered for it (LOCAL-16), writes
    /// the label as a later record (DATA-10), and sends the list again either way.
    /// </summary>
    public sealed record SetLabel(int Listing, int Id, LabelChoice Choice) : UiMessage;

    /// <summary>
    /// The player dragged a panel to a new place, or flipped its switch, in the interactive mode (docs/overlay.md
    /// "Placing a Panel"). The app keeps only a valid entry (<see cref="PanelEntry.IsValid"/>, LOCAL-16), and answers with
    /// an <see cref="AppMessage.PanelsState"/> of what it holds either way.
    /// </summary>
    public sealed record SetPanel(PanelName Panel, bool Shown, PanelCorner Corner, double X, double Y) : UiMessage
    {
        /// <summary>The entry the message asks for.</summary>
        public PanelEntry ToEntry() => new(Panel, Shown, Corner, X, Y);
    }

    /// <summary>The longest typed question the app takes, in characters (LOCAL-17); a longer one is refused.</summary>
    public const int LongestTypedQuestion = 500;

    /// <summary>
    /// The conversation panel asks for the history as it opens; the app answers with an
    /// <see cref="AppMessage.Conversation"/> (docs/overlay.md "The History").
    /// </summary>
    public sealed record ListConversation : UiMessage;

    /// <summary>
    /// A question the player typed in the conversation panel (docs/overlay.md "Typed Questions"), at most
    /// <see cref="LongestTypedQuestion"/> characters: an exchange with the LLM offered no action, whose text is matched
    /// against no phrase (LOCAL-17). It is never logged (DATA-19).
    /// </summary>
    public sealed record AskTyped(string Text) : UiMessage
    {
        /// <summary>Never the text, so that a record printed by mistake can't put it in a log.</summary>
        public override string ToString() => $"AskTyped {{ Length = {Text?.Length ?? 0} }}";
    }

    /// <summary>
    /// The player asked on the Status page to try voice again, as the tray's "Try voice again" does; the app takes it
    /// only while it offers it (<see cref="AppMessage.VoiceState"/>).
    /// </summary>
    public sealed record TryVoiceAgain : UiMessage;

    /// <summary>
    /// The player clicked "Switch on" on Game Telemetry or Status: the app adds what telemetry needs, as an action, on
    /// this click alone (docs/telemetry.md "The Setup Check", GAME-4).
    /// </summary>
    public sealed record SwitchOnTelemetry : UiMessage;

    /// <summary>
    /// The player picked <paramref name="Hotkey"/> as the overlay's hotkey, pressed in the page's own field, or cleared
    /// it with null. The app keeps only a combination it registered, and answers with an
    /// <see cref="AppMessage.OverlayHotkeyState"/> either way.
    /// </summary>
    public sealed record SetOverlayHotkey(Hotkey? Hotkey) : UiMessage;

    /// <summary>
    /// The Phrases page asks for the fixed phrases whose action has no keyboard binding; the app answers with an
    /// <see cref="AppMessage.Phrases"/>.
    /// </summary>
    public sealed record ListPhrases : UiMessage;

    /// <summary>
    /// The player asked the app to update the store of places, in a child process with the game's folder the app finds:
    /// an action that runs to its end when the window goes, with no progress and no cancelling, refused while no game
    /// folder is found.
    /// </summary>
    public sealed record UpdateGameData : UiMessage;

    /// <summary>
    /// The window kept or deleted the key of <paramref name="Service"/> in Credential Manager itself (DATA-25), such
    /// as <c>anthropic</c>: its name and nothing else, so that the key crosses the pipe in neither direction and whether
    /// one is set stays the app's to say.
    /// </summary>
    public sealed record KeyChanged(string Service) : UiMessage;

    /// <summary>
    /// The player asked the app to make the clips with the speaking voice it holds: an action that runs to its end when
    /// the window goes, refused while the voice is not loaded.
    /// </summary>
    public sealed record MakeClips : UiMessage;

    /// <summary>
    /// The player asked the app to play a clip and speak a made-up answer: an action cancelled when the window goes,
    /// refused while the voice is not loaded.
    /// </summary>
    public sealed record TestSpeech : UiMessage;

    /// <summary>
    /// The player switched the debriefs <paramref name="On"/> or off, as <see cref="SetCallouts"/> does the callouts.
    /// </summary>
    public sealed record SetDebriefs(bool On) : UiMessage;

    /// <summary>
    /// The player switched Mags's remarks <paramref name="On"/> or off, as <see cref="SetCallouts"/> does the callouts.
    /// </summary>
    public sealed record SetRemarks(bool On) : UiMessage;

    /// <summary>
    /// The player switched the silent mode <paramref name="On"/> or off on the Audio page (docs/voice.md "The Silent
    /// Mode"). The app answers with a <see cref="AppMessage.SettingsState"/> of what was written.
    /// </summary>
    public sealed record SetSilentMode(bool On) : UiMessage;

    /// <summary>
    /// The player picked the playback device <paramref name="Id"/> to speak on, or Windows' default with null, as
    /// <c>voice output</c> does. The app keeps only a device it lists as connected, and answers with an
    /// <see cref="AppMessage.PlaybackDevices"/> either way.
    /// </summary>
    public sealed record SetPlaybackDevice(string? Id) : UiMessage;

    /// <summary>
    /// The player picked the microphone <paramref name="Id"/> for push-to-talk, or Windows' communications default
    /// with null. The app keeps only a device it lists as connected (LOCAL-13), and answers with an
    /// <see cref="AppMessage.Microphones"/> either way.
    /// </summary>
    public sealed record SetMicrophone(string? Id) : UiMessage;

    /// <summary>
    /// The player picked <paramref name="Key"/>, one of F13 to F24, as the voice chat's mute key. The app keeps it only
    /// when nothing makes it unusable (LOCAL-13), and answers with a <see cref="AppMessage.MuteKeys"/> either way.
    /// </summary>
    public sealed record SetMuteKey(string Key) : UiMessage;

    /// <summary>
    /// The player asked the app to send the mute key once, five seconds on, for the chat to record it: an action,
    /// cancelled when the window goes, which then sends nothing.
    /// </summary>
    public sealed record SendMuteKey : UiMessage;

    /// <summary>
    /// The player asked the app to hold the mute key for five seconds, to see the chat mute: an action, cancelled when
    /// the window goes, which lets the key up at once.
    /// </summary>
    public sealed record TestMuteKey : UiMessage;

    /// <summary>
    /// The player asked to pick the <paramref name="Mode"/>'s push-to-talk button, by a press within 10 seconds: an
    /// action, refused while no window of the UI's process is in front (DATA-26), cancelled when the window goes.
    /// </summary>
    public sealed record PickButton(ButtonMode Mode) : UiMessage;

    /// <summary>
    /// The player asked to forget the <paramref name="Mode"/>'s push-to-talk button, as <c>voice clear</c> does. The app
    /// answers with a <see cref="AppMessage.SettingsState"/> of what was written.
    /// </summary>
    public sealed record ClearButton(ButtonMode Mode) : UiMessage;

    /// <summary>
    /// The player cancelled the action <paramref name="Id"/>. One that has ended, or another's ID, is ignored, so that
    /// a cancel that crossed the action's end cancels nothing else.
    /// </summary>
    public sealed record CancelAction(int Id) : UiMessage;

    /// <summary>
    /// The settings window closed, while the UI may stay connected for the overlay, so that the app cancels an action
    /// that needs the player at the window, as the connection's going does.
    /// </summary>
    public sealed record WindowClosed : UiMessage;

    /// <summary>
    /// The Voice Files page asks what voice's files need; the app answers with an <see cref="AppMessage.DownloadOffer"/>.
    /// </summary>
    public sealed record OfferDownloads : UiMessage;

    /// <summary>
    /// The player consented to the offer <paramref name="OfferId"/>: the app downloads exactly what it offered, or
    /// refuses an offer it did not give this window or that no longer matches what is missing.
    /// </summary>
    public sealed record StartDownloads(int OfferId) : UiMessage;

    /// <summary>The UI's first message: the protocol's version it speaks.</summary>
    public sealed record Hello(int Version) : UiMessage;

    /// <summary>
    /// The player switched the callouts <paramref name="On"/> or off. The app writes it and answers with a
    /// <see cref="AppMessage.SettingsState"/> of what was written.
    /// </summary>
    public sealed record SetCallouts(bool On) : UiMessage;

    /// <summary>
    /// The player switched Start with Windows <paramref name="On"/> or off. The app applies it as the tray's item does
    /// and answers with a <see cref="AppMessage.SettingsState"/> of what was written.
    /// </summary>
    public sealed record SetStartWithWindows(bool On) : UiMessage;

    /// <summary>
    /// The player flipped the General page's Overlay switch: the app switches the overlay as the tray's "Overlay" does,
    /// and answers with a <see cref="AppMessage.SettingsState"/> of what was written.
    /// </summary>
    public sealed record SetOverlay(bool On) : UiMessage;

    /// <summary>
    /// The player picked the game's <paramref name="Folder"/> with the folder dialog, or cleared it with null. The app
    /// checks it (GAME-21), writes it or refuses it, and answers with a <see cref="AppMessage.SettingsState"/>, after
    /// which a <see cref="AppMessage.GameFolderRefused"/> says why one was not kept.
    /// </summary>
    public sealed record SetGameFolder(string? Folder) : UiMessage;

    /// <summary>
    /// The window opened while the setup was not seen has closed, whether the player finished the walk or left it, so
    /// that the app no longer opens it by itself at its start (docs/app-pipe.md "The Settings").
    /// </summary>
    public sealed record SetupSeen : UiMessage;
}

/// <summary>
/// The UI's messages' JSON, generated at build time so that no reflection is needed under NativeAOT. Every value a
/// case holds must be there, so that a message without one is no message, not one with its default.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(UiMessage))]
internal sealed partial class UiMessageJsonContext : JsonSerializerContext;
