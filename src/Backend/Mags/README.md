# Mags

The background executable: one NativeAOT program that is both the background app and the console commands (ADR 0001, `docs/app-commands.md`). It joins the layers below it: the adapters from the game's sources into the ledger (`docs/ledger.md` "The Raw Events") and the store, the wiring, the tray, the settings, and the reports. How it runs is `docs/app.md`, and how it is installed and updated `docs/app-install.md`.

## Entry Points

- `Program` and `AppCommands`: the command line, defined with `System.CommandLine`; with no command, the background app.
- `App/BackgroundApp`: the background app and its wiring (`docs/app-wiring.md` "The Wiring").
- `App/LedgerInput`: the adapters from the sources into the ledger's input.
- `App/NotesFile`: Mags's notes on the player, `notes.json`, which `keep_note` writes and `mags notes` and the settings window's Mags's Notes page list and erase (`docs/crew-member-store.md` "Mags's Notes"); `App/NotesAsks` answers the page (`docs/app-pipe.md` "Mags's Notes").
- `Install/Installer`: Velopack's start, the first line of `Main`, which runs an install's hooks (`docs/app-install.md` "The Install").

## Folders

- `App/`: the background app, the adapters, the settings, the tray and its Windows calls in `Native/`, and the settings window's actions, one at a time, in `Actions/` (`docs/app-pipe.md` "The Actions").
- `Install/`: Velopack's start, its locator, the folders' guard, the uninstall hook, and the look for an update: the feed's setting, its source and downloader, the checks Velopack lacks, and the updater the background app runs, which also applies an update.
- `ConsoleCommands/`: every console command, the telemetry ones in `Telemetry/`.
- `VoiceFiles/`: voice's downloads, which `mags setup` and the settings window's Voice Files page both run: what is missing, the pinned download, Kokoro's unpacking, and the page's offers (`docs/voice.md` "Setting Voice Up").
- `Reports/`: the console report, and the report window's pages from the same rows (`ReportPages`).
- `Labelling/`: the `label` command's questions, the answers' fields both it and the report window write (`LabelChoiceAnswers`), and the window's list of unplaced entries (`UnplacedListing`).
- `Recordings/`: summarising a recorded session.

## Dependencies

- **References**: `Mags.Core`, `Mags.Game.Telemetry`, `Mags.Game.GameLog`, `Mags.Ledger`, `Mags.Voice`, `Mags.Places` and `Mags.GameData`, and `Mags.Store` through `Mags.Voice`; the package `Velopack` (ADR 0045).
- **Must not be referenced** by any project but the tests: it is the top layer (`docs/app-wiring.md` "The Projects"). `Mags.GameData` runs only in a command's process, never in the background app (`docs/locations.md` "The Store").

## Tests

`tests/Mags.Tests/`: `App/`, `Install/`, `ConsoleCommands/`, `Labelling/`, `Recordings/`, `Reports/` and `VoiceFiles/`, with `AppCommandsTests.cs` and `BuildVersionTests.cs` at its root.
