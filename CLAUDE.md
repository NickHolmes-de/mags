# Mags Project Guidance

A companion app for Star Citizen, written in C# and published as one NativeAOT executable that runs in the background. It records every session from the game's local telemetry service and `Game.log`, keeps each change of the player's balance, each ship's fuel at its stops and the contracts taken, with what was happening at the time, and reports what earned money per hour (by activity, ship and the faction behind a contract), what each ship costs to run over time, and how much fuel it uses between locations. Later phases add voice, both ways: spoken commands it carries out, questions about the ledger, and callouts and debriefs. An LLM handles what is a language problem and nothing else. Phase 1 reads the report in the console; then an overlay, a window of its own over the game and never inside it, gives the report a window and shows derived readings, as the Stream Deck does after it. Phase 1 is for the developer's own use. The brief is `docs/brief.md`.

## Ground Rules

- **Nothing about the developer is published**: no name but the handle `NickHolmes-de`, no email address, nothing about their PC (its name, user, paths or hardware), no game account names, and no keys or tokens, in a file, a commit, an issue, a milestone, a comment or a log, because the repo and its issues are public. When in doubt, Claude stops and asks.
- **Nothing touches the game's process**: no injection, no reading its memory, because Easy Anti-Cheat must have nothing to object to.
- **The code stays NativeAOT-compatible**: no serialisation or other code that relies on reflection, and every AOT or trim warning is fixed, because the app ships as one native executable.
- **It acts in the game only on the player's command**, never on its own judgement, so that it stays a voice-command tool and not automation.
- **The code computes every figure it gives the LLM**: the LLM may choose, in a query the code checks, which figures the code computes (`docs/crew-member-query.md` "The Query"), and is asked to say each as given. Nothing checks the answer's figures in the app; `measure-llm` reports the sentences with a figure no result held (`docs/voice-llm-checking.md` "Checking the Answer").
- **The player's data stays on the PC**: the ledger, telemetry frames and `Game.log` lines are never committed, never written to the app's log, and reach an outside service only as the fields an allow-list names, because they are personal data (`docs/brief.md` "Personal Data").

## Neighbouring Repositories

- The earlier project, a Stream Deck plugin this app grew out of, is a private repo, read for reference only. Its local path and the commit its code is carried over from are in `.local/sources.md`, which is not committed, so that this repo does not name it. What is carried over is listed in `docs/brief.md` "Starting Point".

## Working Conventions

- Conventions: core, with security, version-stamp, publish.
- Exception to `STANDARD.md`'s private GitHub repo: the repo is public, under the MIT licence (`LICENSE`), so that others can read and use the code. So the privacy ground rule holds for everything in it and on GitHub.
- Exception to the standard's `.gitignore`: the developer's working notes are ignored through `.git/info/exclude`, so that their file's name is not published.
- Exception to the standard's ADRs: an ADR that is folded or superseded in full is deleted, with its index line, so that nothing no longer current can be read and acted on; git keeps it. A point folded or superseded alone stays, and its ADR's status names the document that governs it now (`docs/adr/README.md`).
- Commits are authored as `NickHolmes-de` with GitHub's no-reply address, set in this repo's local git config, never the global identity.
- Exception to the standard's commit messages: they carry no `Co-Authored-By` trailer, and a pull request no attribution line, so that the history names only the developer. `.claude/settings.json` turns Claude Code's attribution off to match.
- A task's Done: is met by its code and tests, never by a scenario set up in the game, since the game can't be put in a given situation at will. What needs the running game, a microphone or a listener the developer sees as they use the app in play, and they file what is wrong as they find it.
- Before a task's commit, a diff that changes code, a script or a project file, or that deletes or moves a section of a document, is reviewed with `/code-review` at medium effort, and what it finds in the diff is fixed in the same commit, so that a bug or a broken citation is caught while the work is fresh (#684). A diff that only adds to or rewords a document is not reviewed. No review of a whole phase is run: what a rule can catch is an analyser's or a banned API's (#359), and a point of style no rule enforces is not reviewed for.
- The version's minor number is the milestone being worked towards, in the order of "Milestones" (Phase 1: The Ledger is 0.1), raised by hand in `Directory.Build.props` when the next one starts. A milestone outside the order keeps the version already set.

## Languages

- C#, PowerShell: the standard's rules.
- Exception to `languages/data-formats.md`, its scope under "What these rules cover": data formats are out of scope, because the repo keeps no data in a format of its own. Its XML and INI files are the game's, kept as test samples, and the JSON the app writes (the ledger, the settings, the places' store) lives in the player's app folder, never in the repo, and only the app reads it (`docs/app-files.md` "Where Its Files Live"). So `.editorconfig` has no `[*.{xml,xsd}]` section and `.gitignore` no `!.vscode/extensions.json` line.
- Exception to `languages/csharp.md` "The Global Analyser Config": `Mags.globalconfig` turns CA1711 off beside CA1710, so that a type's name may end in what it is, such as `InputQueue`.

## Build and Test

- `pwsh scripts/check.ps1` analyses the scripts (PSScriptAnalyzer), checks that `InternalsVisibleTo` names only `Mags.Tests` (`docs/app-wiring.md` "The Projects") and that `src/UI/` references only `src/Shared/` and `src/Shared/` nothing, fetches SQLite's pinned DLL into `artifacts/tools/` if absent and checks it (`scripts/get-sqlite.ps1`, ADR 0031), builds the solution and runs its tests. It prints only what needs reading, and exits 0 when everything passes, 1 when something fails, and 2 when the analyser is missing or crashes twice on one script.
- PSScriptAnalyzer 1.25.0 is installed per user: `Install-PSResource PSScriptAnalyzer -Version 1.25.0 -Scope CurrentUser`.
- `pwsh scripts/check.ps1` also fails on an AOT or trim warning, since `PublishAot` runs those analysers in every build and warnings are errors, so that one never slips in between publishes.
- CI runs `scripts/check.ps1 -Configuration Release` on each push to `main` and each pull request, on GitHub's runners (`docs/ci.md`). The release workflow, started only by hand on `main`, packs a draft release there (`docs/app-install.md` "The Release Workflow").
- `pwsh scripts/check-privacy.ps1` scans the tracked files, the staged changes and the commits not yet pushed for the developer's personal details, as git's pre-commit hook and before every push. `-Path <file>` scans only that file, and every issue body or comment file is scanned with it before it is posted (DEV-4). `docs/security/README.md` "The Privacy Scan".
- `pwsh scripts/check-secrets.ps1` scans the commits not yet pushed for secrets, before every push (`docs/security/README.md` "The Secret Scan").
- The scripts a task rarely runs, each described in its document:
  - `scripts/publish.ps1`, the two executables (`docs/app-install.md` "Building a Release");
  - `scripts/pack.ps1`, a release (the same section);
  - `scripts/check-package.ps1`, a package's privacy scan (`docs/security/README.md` "The Privacy Scan");
  - `scripts/measure.ps1`, the running app against the brief's targets (`docs/app-measuring.md` "Measuring");
  - `scripts/check-acceptance.ps1`, the in-game checks the log has evidenced, whose list is frozen (`docs/acceptance.md`).
- Exception to `languages/csharp.md` "Layout": projects are in three folders under `src/`, `src/Backend/`, `src/UI/` and `src/Shared/`, so that the UI can't reach the backend's code, and one test project, `tests/Mags.Tests`, tests every project, in place of `tests/<Project>.Tests/` per project, so that `InternalsVisibleTo` names one assembly (`docs/app-wiring.md` "The Projects").
- Exception to `languages/csharp.md` "Tests", its names: a test name may have two parts (`Method_Result`) where there is no condition, or more than three where the condition or the result has two, so that no name gets a filler condition such as `_Always_`. A failure still names what was tested, the case and the result. A name with a condition and one result is `Method_Condition_Result`.
- Exception to `languages/csharp.md` "Tests", its mirrored files: a test file may be named for a feature whose behaviour spans several files (`Store/SqliteTests.cs`, `Places/DistancesAndNamesTests.cs`), so that a feature's tests stay together. A test of one file's behaviour is in that file's mirror.
- A first build most often fails on these rules:
  - CA1305: a culture-sensitive call without a culture.
  - CA1822: a member that reads no instance data is static.
  - CA1716: no parameter or member named after a Visual Basic keyword (`step`, `to`, `default`, `next`).
  - IDE0005: an unnecessary using.
  - IDE0130: a namespace that doesn't match the folder.

## Planning

- The repo is `NickHolmes-de/mags`.
- Area labels, one per issue:
  - `area:game`: the game's telemetry, `Game.log`, the game-state layer, finding the game, and sending actions.
  - `area:ledger`: recording play (balance changes, fuel, contracts), grouping it into runs and legs, and the reports.
  - `area:voice`: speech in and out, spoken commands, and the LLM.
  - `area:app`: the background app, its tray icon, the console report, and front ends: the overlay and its report window, and the Stream Deck.
  - `area:security`: the security requirements, the threat model and the secret and privacy scans (`docs/security/`).
  - `area:docs`: the documents.
  - `area:conventions`: bringing the repo in line with the shared conventions standard (`/check-conventions`'s findings).

## Milestones

The order of work, by title. The line marked `(current)` is the current milestone, wherever it stands. A milestone's scope is its description on GitHub.

- Text in Place of Speech (current)
- The Notebook and Goals
- Ship Builds
- Phase 4: Front Ends
- The Ledger's Store
- Phase 5: Extending Capabilities
- A Voice for Mags

Outside the order, besides Backlog Grooming. Exception to `standard/planning.md` "Milestones", where only `Backlog Grooming` and rolling milestones stand outside the order: this one is neither, and stands outside it so that it takes no version of its own under the minor-number rule in "Working Conventions".

- Star Citizen 5.0: started when a 5.0 build, PTU or LIVE, first starts the telemetry service, and done in whichever phase is current then, so that it takes that phase's version.
