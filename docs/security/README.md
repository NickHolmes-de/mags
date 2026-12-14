# Security

What the project must defend: the developer's privacy, since the repo is public; the player's own data, which it gathers from every session and keeps for years; the player's API keys, from the phase that adds voice; and the game itself, which it may only ever act on at the player's command. These are specified before they are built, so that everything built from the first phase on is built to them, and each phase starts by reading the requirements tagged for it.

These are the `security` extra's rules (`standard/tiers.md` "The Extras"). Its other files are `scripts/check-secrets.ps1` and `.gitleaks.toml`, and its issues take the `area:security` label.

## Documents

Each document is listed here once it is written, with its prefix where it holds requirements.

- [Security](README.md) (this document): how a requirement is written and tagged, the phases, the secret scan, the privacy scan, and the starting point the other documents build on.
- [Threat Model](threat-model.md) (`R` identifiers, no requirements): the method, the assets and actors, the accepted risks, what makes it run again, and where its parts are.
- [The Threats, by Boundary](threats-by-boundary.md) (`T` identifiers): the threats across each trust boundary, scored, with their mitigations in short.
- [The Driving Threats](driving-threats.md): the threats that score highest, ranked for each phase, with their mitigations in full.
- [The Player's Data](player-data.md) (`DATA`): where the app keeps its files, what the ledger keeps, what its log may hold, the ledger's integrity, the player's voice and words, the overlay's history, reading the keyboard for the settings window, what may leave the PC, and the API keys, the settings window's key field among them.
- [Local Endpoints](local-endpoints.md) (`LOCAL`): the local channels the app opens, from `[Overlay]` the overlay's, from `[Install]` the named event and from `[FrontEnds]` the Stream Deck plugin's, who may reach them, the overlay's and the report window's messages and typed questions, the settings window's actions over the overlay's channel and the child process one starts, and the UI's start.
- [The Game](the-game.md) (`GAME`): what the app may do to the game's process and files, what CIG's terms say, the game's folder, how it bounds the telemetry and `Game.log`, the overlay, its watch of the front window and its interactive mode, the settings and report windows beside the game, and acting in the game on a spoken command.
- [Cloud Services](cloud-services.md) (`CLOUD`): from `[Voice]`, where a request to a cloud service goes, which services may be chosen, the bounds on requests, and how a response and the LLM's answer are treated; from `[Crew]`, UEX's terms and the bounds on the daily download of its prices.
- [The Install and Its Updates](install-and-update.md) (`INSTALL`): from `[Install]`, the install's folder kept apart from the player's data, uninstalling, the update feed, what is checked before an update is applied, what an update sends and logs, and signing.
- [Development](development.md) (`DEV`): the privacy and secret scans' place in the work, keeping the developer's paths out of the build and the player's data and voice out of the working copy, the build's inputs, the package and the tool that packs it, the secret scan's reach, and the workflows on GitHub.
- [Requirements Met](requirements-met.md): how each requirement of a closed phase is met, one table per phase.

## How a Requirement Is Written

A requirement says MUST, SHOULD or MAY, in capitals and only in capitals, as RFC 2119 defines them and RFC 8174 reads them: MUST is absolute, SHOULD may be departed from only for a reason written beside it, MAY is a permission. Lower-case "must" is ordinary English and carries no requirement. Each requirement is one statement that a test, a check or a reading of the system can confirm or refute.

Each requirement has an identifier and a phase tag, in this form:

> **<PREFIX>-1** `[<phase>]` The <component> MUST <do one thing that can be checked>.

- **The identifier** is the document's prefix and a number, never reused once given, so that a citation never comes to mean another requirement. A requirement withdrawn keeps its identifier, with no phase tag, and in its place one line saying the ADR that withdrew it and what it required, so that an old citation still leads somewhere; it is cited nowhere else, and `requirements-met.md` drops its line. Each document's prefix is in its line in "Documents". Other documents, the threat model's mitigations and `requirements-met.md` cite requirements by identifier.
- **The phase tag** names the phase by whose close the requirement must hold: `[Ledger]`, `[Voice]`, `[Crew]`, `[Install]`, `[Overlay]`, `[FrontEnds]` or `[Public]`, from the table in "The Phases". A requirement holds in its phase and every phase after it. A phase's start finds its own requirements with one search for its tag (`Select-String -SimpleMatch '[Ledger]' -Path docs/security/*.md`), and reads those of earlier phases that it is the first to touch.

A requirement that matters only from a late phase MAY be stated in a sentence, with its tag, rather than specified in full: it is written in full when that phase is planned. A decided page beats an exhaustive one.

## The Phases

The phases are milestones, or markers not yet planned, in the order of work (`CLAUDE.md` "Milestones"). This table is the one list of them.

| Phase | What exists | What it means for security |
|---|---|---|
| `[Ledger]` Phase 1: The Ledger | The background app on the developer's PC. It reads the game's telemetry service on `127.0.0.1`, which has no authentication, and tails `Game.log`, writes the ledger to disk, and prints its report in the console | The player's data at rest on the PC, for years. Telemetry and `Game.log` are input from outside the app, so they are bounded and checked, and text from them is printed only once it can't steer the terminal. The app opens no endpoint. Nothing reaches the internet |
| `[Voice]` Phase 2: Voice | Speech in and out, and the LLM, through cloud services; spoken commands carried out in the game | API keys held on the PC. The player's voice and the allow-listed fields leave the PC. The LLM's output drives game actions, and text from the game (contract titles, other players' names on 5.0) reaches the LLM, so its output is untrusted input: it picks only from the game's actions and the ledger's queries, and a destructive action is confirmed by voice |
| `[Crew]` The Crew Member | The crew member's milestones, from The Crew Member's Store to prices and shops, as one phase, whose table in `requirements-met.md` is written when the last of them closes (#399): the store over the ledger, the places and the game's data, the notebook of what the player tells it, and the daily download of UEX's prices; and the workflows on GitHub that build and test the repo and pack a release as a draft (ADR 0056) | The notebook keeps what the player asked it to keep, never their words. The first request the player did not make at that moment: UEX's whole tables, once a day, with their token, carrying nothing about them. UEX's names are text others wrote, treated as the game's. A workflow runs others' actions with the repo's token, and a fork's pull request runs it too |
| `[Install]` Package and Install | The installer, per user and without elevation, the app updating itself from a feed the settings name, and uninstalling, with Velopack (ADR 0045); a named event that a second start sets | The first way for code to reach the PC after the install: a package is trusted by the hashes its feed gives, and nothing signs either, so the feed is a source the player chose. An install folder beside the player's data, which no install, update or uninstall may reach. The update's checks run outside play, and say nothing about the player |
| `[Overlay]` Phase 3: The Overlay | The UI process (ADR 0043): the settings window, the report window, and derived readings in a transparent window kept on top of the game, fed by the background app over a named pipe that takes the settings' changes back. The settings window is built in the milestone The Settings, before Phase 3 (ADR 0052), with its requirements tagged here: its pages start downloads, the store of places' update in a child process, the mute key's send and a button's pick in the background app, and the background app registers the overlay's hotkey | The first local channel, reachable only by the player's account, and through it the first actions the player starts from a window. An API key typed into a second process. A window over the game, which must stay clear of Easy Anti-Cheat by touching nothing of the game |
| `[FrontEnds]` Phase 4: Front Ends | The Stream Deck plugin, a separate process, talking to the app over a local channel | A second local channel, held to the same rules as the overlay's, and one that takes commands |
| `[Public]` Publishing | A marker, decided once the developer trusts the report (#25) and CIG's support has been asked (#149, #150): the app handed to other players | A build others run, so its integrity matters. Their data and their keys are their own, and the app reports nothing about them to anyone |

## The Secret Scan

No secret (a key, token or password) is ever committed. `pwsh scripts/check-secrets.ps1` scans the commits not yet pushed with gitleaks, at the version pinned in the script, downloaded into `artifacts/tools/` and checked by its SHA-256. Its rules are `.gitleaks.toml`: gitleaks' defaults and an allowlist, each entry with its reason. A finding that is no secret, such as a pinned SHA-256, is ignored by its exact fingerprint (commit, file, rule and line) in `.gitleaksignore`, with its reason, so that the same value anywhere else is still flagged and no commit has to be rewritten. It runs before every push, in the pre-push check where the repo has one. A secret it finds is removed before the push, and a secret that was pushed is replaced, since removing it from history does not unpublish it. The defaults find a key of each cloud service the app calls (DEV-14): Anthropic's, by the rule `anthropic-api-key`, checked on a made-up key in a throwaway repo (`docs/voice-llm-allow-list.md` "The Keys").

## The Privacy Scan

The repo and its issues are public, so nothing about the developer is published (`CLAUDE.md` "Ground Rules"). `pwsh scripts/check-privacy.ps1` matches a list of patterns against the names and contents of the files in git's index, the identity git would record for a commit, and the commits not yet pushed with their authors, messages and changes. It runs as git's pre-commit hook (`-InstallHook`), and again before every push, since a commit message is written after the hook runs.

- **A file given with `-Path`** is scanned instead, by its name (not its folder, which may hold the user's name) and its contents. The contents are read as UTF-8 lines, and as single-byte and UTF-16 text so that a path inside a binary is found. It scans an issue body or comment before it is posted (DEV-4), and `scripts/publish.ps1` scans the executable with it (DEV-6).
- **A package is scanned with `pwsh scripts/check-package.ps1 -Path <package>`**, which unpacks each package given under `artifacts/scan/` and scans every entry, with a list of every entry's full name, so that a detail in a compressed archive or a folder's name is found, and fails a package whose files don't all unpack (DEV-16). `-PatternFile` scans with other patterns, such as a made-up marker's.
- **The patterns are kept outside the repo**, in `mags/privacy-patterns.txt` under the user's roaming application data, since a pattern is itself what it protects. A clone without the file can't be scanned, and the scan says so.
- **A finding names where it is and the pattern's number**, never the matching text, so that the scan's output can be shown or logged safely.
- **A detail it finds is removed before the commit or the push.** One that was pushed can't be taken back: history is never rewritten, and a pushed commit may already have been copied, so prevention is the only control.

## The Starting Point

### Principles

Every document of `docs/security/` follows these.

1. **The player's data stays on the PC.** Nothing is collected that no feature uses, and nothing leaves the PC but the fields an allow-list names, so that a sent field is a decision and not a default.
2. **Local channels, for the player alone.** Every channel the app opens is reachable only from the PC, by the player's own processes, and checks who is calling, since a port on `127.0.0.1` is reachable by every process of every user and every web page on the PC.
3. **The LLM's output is untrusted input.** It chooses among the game's actions and the ledger's queries, each checked before it runs, never free code or raw keys, so that text injected through the game or a misheard command can do no more than a command could.
4. **Secrets are kept by Windows**, never in a plain file, a log or the repo, so that copying the app's folder copies no key.
5. **Nothing touches the game's process**, so that Easy Anti-Cheat has nothing to object to.
6. **Nothing about the developer is published.** The repo, its issues and its commits are public, so they carry only the handle `NickHolmes-de` and GitHub's no-reply address, and nothing about the developer's PC or game accounts.

### Decisions Already Made

- The ground rules: `CLAUDE.md` "Ground Rules".
- What is personal data, and where it may go: `docs/brief.md` "Personal Data".
- Acting only on the player's command, and confirming a destructive action: `docs/brief.md` "Voice".
