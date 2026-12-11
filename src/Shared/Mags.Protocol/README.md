# Mags.Protocol

The pipe's protocol, which the background app and the UI executable share (ADR 0043): a message's frame and its bound, the messages of each direction and their source-generated JSON, the reasons for a refusal, each end of a connection, both halves of the handshake, and the names both executables share. What it is is `docs/app-pipe.md`. It holds what both sides need and nothing else, so that the UI reaches none of the backend's code.

## Entry Points

- `UiEnd` and `AppEnd`: the UI's end and the app's end of a connection, the only way a message is read or written. Each reads one direction and writes the other, one write at a time. `UiEnd` owns its stream; `AppEnd` does not, and makes the server's half of the handshake (`AnswerHelloAsync`, ending in a `ClientHandshake`) and refuses a client (`RefuseAsync`), logging nothing.
- `PipeFraming`, internal: reading and writing one message of either direction, each through its own context, with the bound; `PipeProtocolException`, with its `RefusalReason`, for a message that breaks it.
- `AppMessage` and `UiMessage`: the messages, one closed record hierarchy per direction with its cases nested, each with its own source-generated context (`docs/app-pipe.md` "The Messages"); `AppActivity`, the app's state's nested hierarchy.
- `RefusalReason`: why a connection was refused, a fixed set the UI puts into words, with each one's sentence for the log (`Sentence`).
- `SettingsPage`: the settings window's pages in order (`docs/app-ui.md` "The Settings Window"), each written as its camelCase name (`Name`, `Find`), in `showPage` and after the page argument; and `KeySection`, Key Bindings' sections, written the same way (`Name`, `FindSection`), in `showPage` and after the section argument.
- `TelemetryService`, `BuildOffer`, `VoiceCondition` and `AnswersOff` (`Status.cs`): the telemetry service Status and Game Telemetry show, what the build offers, and voice's state with its notes, each typed, so that no text of the tooltip crosses the pipe.
- `VoicePanelStage`, `ChatMuted` and `ConversationKind` (`Conversation.cs`): the voice panel's stage and a line's kind, for the overlay's `voiceStage` and `conversationLine` (`docs/overlay.md` "The Voice Panel").
- `FuelName`, `TripVerdict` and `TripFuelKind` (`Readings.cs`): a fuel's kind, what the trip's callout would say of it, with the callout's rule (`VerdictOf`), and one kind of the trip fuel panel's reading, for the overlay's `tripFuelReading` (`docs/overlay.md` "Trip Fuel"); and `ActivityName`, `OpenRunReading` and `LastRunReading`, a run's activity and the earnings panel's open and last runs, for `earningsReading` (`docs/overlay.md` "Earnings").
- `ReportPageName`, `ReportTable` and `ReportPeriod` (`Report.cs`): the report window's pages, a table of a page as rows of cells, and its periods, all time or a month, with the check of one (`IsWellFormed`), for `reportPeriods`, `reportPage` and `askReport` (`docs/report-window.md`).
- `LabelChoice`, `LabelChoices`, `UnplacedKind`, `UnplacedEntry` and `UnknownCharges` (`Labels.cs`): an answer to what an unplaced entry is, the answers offered for a credit, a debit and a charge, and the unplaced entries' list, for `unplacedEntries` and `setLabel` (`docs/ledger-runs.md` "The Question").
- `NoteBounds` and `NoteErasure` (`Notes.cs`): the bounds of Mags's notes as they cross the pipe, with the check of an erase (`Holds`), and what became of an erase, for `notes`, `eraseNote` and `eraseAllNotes` (`docs/app-pipe.md` "Mags's Notes").
- `ActionKind`, `ActionOutcome`, `ActionRefusal`, `ActionStep` and `OfferedDownload`: an action's kind, how it ended and why one was not started, each a fixed set, so that no text crosses the pipe about an action; its progress; and one download of the Voice Files page's offer.
- `ButtonMode`, `ButtonRefusal`, `MuteKeyRefusal` and `MuteKeyOption`: a push-to-talk mode, why a picked button or a mute key can't be used, each a fixed set, and one of the keys the mute key may be.
- `DeviceOption`: a connected playback device in `playbackDevices`, or a microphone in `microphones`, with its ID, name and whether it is Windows' default.
- `UnboundPhrase`: a fixed phrase whose action has no keyboard binding in `phrases`, with its variants, where the game's key-bindings screen shows its action, and the action's map and name.
- `Hotkey` and `HotkeyRefusal`: a combination of a key, as the game names it, and Ctrl, Alt, Shift and Win, as the overlay's hotkey, with the rule for which may be one (`IsAllowed`) and its text for a player; and why one was not kept or was let go, a fixed set.
- `GameFolderProblem`: why a game's folder set is not used, or one picked was not kept, a fixed set the window puts into words, so that no path crosses back in a reason.
- `Text/UnsafeCharacters`: the characters GAME-13 names, with `Replace`, which puts `?` in place of each, and `Remove`, which takes them out, so that both executables clean text through one function (GAME-22, `docs/overlay.md` "The Panels").
- `PipeClient`: the client's half of the handshake, an instance holding the pipe's name and its waits, whose `ConnectAsync` works through a `UiEnd` and ends in a `PipeHandshake`.
- `Contract`: what both executables share, as constants: the protocol's version, `ProtocolVersion`, now 38; the pipe's, `Mags.BackgroundApp` (`docs/app-pipe.md` "The Pipe"), which the server serves and the client opens; the UI's single instance, which the background app waits on before an update; and the UI's arguments: the overlay's, the page's, the section's, the report window's, its unplaced entries' page's and the one that opens the window without activating it.

## Dependencies

- **References**: nothing.
- **Must not reference** any project: `scripts/check.ps1` fails on a reference from `src/Shared/` (`docs/app-wiring.md` "The Projects").
- **Referenced by** `Mags.Core`, whose `Pipe/PipeServer` serves the pipe, and `MagsUI`.

## Tests

`tests/Mags.Tests/Protocol/`: the framing and each case's round trip and `type`, the client's handshake against the server, and the server's half and refusing (`AppEndTests`) against the client's half or a UI's end; `Text/` for the cleaning.
