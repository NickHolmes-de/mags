# Development

What keeps the developer's details, the player's data and secrets out of the public repo, and what keeps the build's inputs and outputs honest. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `DEV`. The scans themselves are `docs/security/README.md` "The Secret Scan" and "The Privacy Scan". The threats these answer are T21 to T23 and T25, from `[Voice]` T24, from `[Install]` T51, from `[Crew]` T75, and from `[Public]` T31, in `docs/security/threats-by-boundary.md`.

## Nothing About the Developer

The repo, its commits and its issues are public, and what is pushed or posted can't be taken back, so prevention is the only control (T21, T22).

> **DEV-1** `[Ledger]` Every commit MUST be authored and committed as `NickHolmes-de` with GitHub's no-reply address.

> **DEV-2** `[Ledger]` The privacy scan (`scripts/check-privacy.ps1`) MUST pass before every commit, as git's pre-commit hook, and before every push.

> **DEV-3** `[Ledger]` The secret scan (`scripts/check-secrets.ps1`) MUST pass before every push.

> **DEV-4** `[Ledger]` Every issue body and comment MUST pass the privacy scan, from the file it is written to, before it is posted.

> **DEV-5** `[Ledger]` Every build MUST map its source and output paths to a root that names nothing of the PC, so that the executable and its symbols carry no path of the developer's.

> **DEV-6** `[Ledger]` An executable published on the developer's PC MUST pass the privacy scan before it is shared or published.

A build on one of GitHub's hosted runners is not scanned (ADR 0056). It is built from a clean checkout of a pushed commit, from packages and tools pinned and checked by their SHA-256, under the runner's own paths, so every input is public already, and a scan would need the patterns, which are kept off GitHub.

## Nothing of the Player's

A Claude session is an outside service, and a commit is public, so the player's data is never where either can reach it (T23).

> **DEV-7** `[Ledger]` The working copy MUST hold no recording, ledger or copy of `Game.log` but made-up ones, ignored or not; tests and documents use made-up data only.

> **DEV-8** `[Ledger]` The project's Claude settings (`.claude/settings.json`) MUST deny reading the app's data folder: the `Read` tool on its path, and every Bash or PowerShell command whose text names it, by its path or by the `LOCALAPPDATA` variable or .NET's `LocalApplicationData` with the app's name anywhere after it.

- **A path's rule needs the separator right between `Local` and the app's name** (`*Local\Mag*`, `*Local/Mag*`), so that Claude Code's scratchpad, under `AppData\Local\Temp`, never matches when "Mag" comes later in the command, as in the milestone "Mags Speaks" or a `Mags.Tests` filter. A doubled backslash is caught too. What this gives up is a `cd` into `AppData\Local` followed by a relative `Mags`, and a glob over `Local`, neither of which is how a session reaches a folder by accident.
- **A variable's rule lets anything stand between the variable and the name**, since no scratchpad path names a variable.
- **Each rule is listed in the common mixes of case**, since a rule's match is case-sensitive.
- **A rule matches the command's text, not the path it reaches**, so a path built at run time, or a mix of case no rule lists, gets past it. Claude Code's sandbox, whose read deny binds the shell itself, does not run on native Windows, so the text match is the control that holds there.
- **The rules also deny** a command that names Velopack's install folder, `MagsApp`, beside it, which holds no data of the player's, and one that names the background app's mutex, `Local\Mags.BackgroundApp`.
- **The app's old name has no rule**: the developer's folder has moved, and no one else ran a build from before the rename (`docs/app-files.md` "Where Its Files Live").

> **DEV-12** `[Voice]` The working copy MUST hold no recording of a person's voice, ignored or not: clips recorded to measure speech-to-text are kept outside the repo, and tests use synthesised audio or none (T23). A published voice names its speaker as a name does.

## The Build's Inputs

Every input to a build is pinned and checked, so that nothing changes under it unseen (T25).

> **DEV-9** `[Ledger]` Every package MUST come from nuget.org alone, through package source mapping (`nuget.config`), pinned by a lock file, with NuGet's audit failing the restore on a high or critical advisory (`Directory.Build.props`).

> **DEV-10** `[Ledger]` A tool a script downloads MUST be pinned to a version and checked against its SHA-256 before it runs.

> **DEV-13** `[Voice]` A native library or a model file the app loads, such as a local speech model, MUST be pinned to a version and checked against its SHA-256 before the app first loads it, since native code parses it with the player's rights (T25).

The native libraries the app ships are `whisper.cpp`'s (ADR 0013) and SQLite's `sqlite3.dll` (ADR 0031). `scripts/publish.ps1` downloads each into `artifacts/tools/`, checks it by its SHA-256 and copies it beside the executable. SQLite's is fetched by `scripts/get-sqlite.ps1`, which `scripts/check.ps1` also runs before the build, so that the tests load the same checked DLL the app ships; it checks the zip's SHA-256 at the download and the DLL's at every run.

## The Package

From `[Install]`, `scripts/pack.ps1` packs what `scripts/publish.ps1` publishes with Velopack's `vpk` into `artifacts/releases/`: the installer, `Setup.exe`, the full package and each update's delta, and the feed's files (ADR 0045). What the app checks of a package before it applies one is `docs/security/install-and-update.md`. `vpk` puts Velopack's own `Update.exe` and the installer's stub beside the app, native code that runs with the player's rights, so it is held to DEV-10's rule (T25).

> **DEV-15** `[Install]` `scripts/pack.ps1` MUST pack only what `scripts/publish.ps1` has just published, with its privacy scan passed where DEV-6 asks for one, and MUST refuse a build with uncommitted changes, so that every package is the code of one commit, and a version that is not above the latest in `artifacts/releases/`, so that the feed's releases stay in order (T51).

> **DEV-16** `[Install]` On the developer's PC, every file `vpk pack` writes MUST pass the privacy scan before the release is kept, and the full package MUST be scanned entry by entry, each unpacked, since in a compressed archive the scan would find nothing (T22). A release that fails any scan MUST NOT be kept, none of its files.

`scripts/pack.ps1` scans every file `vpk pack` wrote or changed with `check-privacy.ps1 -Path`, and the full package entry by entry with `scripts/check-package.ps1`, which unpacks it under `artifacts/scan/` and scans every entry's full name too. It checks `vpk`'s package and the files NuGet extracted from it, which are what runs, each against a SHA-256 it pins. A pack or a scan that fails deletes the files the release added and puts back the feed's files it changed. No portable zip is made (`--noPortable`), so the release holds nothing the scans don't cover. In the release workflow, `scripts/pack.ps1 -Runner` and `scripts/publish.ps1 -Runner` skip the scans, as DEV-6 says of a runner's build, and refuse that way unless `GITHUB_ACTIONS` is `true` and `RUNNER_ENVIRONMENT` is `github-hosted`. There the latest in `artifacts/releases/` is the latest GitHub release, drafts included, whose full package the script downloads there first and checks against that release's `SHA256SUMS.txt`, and the build runs without the token in its environment (`docs/app-install.md` "The Release Workflow"). What the full package's scan covers:

- **The installer** holds the full package, so the package's scan covers what it holds, and the installer is scanned as a file too.
- **A delta** holds diffs, which the scan can't read even unpacked. It rebuilds the full package of its own release, and it is kept only beside that package once the package has passed, so that nothing it rebuilds was unscanned.

> **DEV-17** `[Install]` `vpk` MUST be a local tool, pinned to its version in `.config/dotnet-tools.json` and restored from nuget.org alone under package source mapping, and `scripts/pack.ps1` MUST check its package as NuGet restored it against a SHA-256 the script pins before it runs it, as DEV-10 says of a tool a script downloads (T25). `vpk` and the `Velopack` package stay at the same version.

From `[Voice]`, a build the developer publishes with the transcript writes the player's words and their data to a file (DATA-30), so it is theirs alone, and the pack is where a release could take it by mistake.

> **DEV-18** `[Voice]` `scripts/pack.ps1` MUST publish without the transcript (DATA-30), and MUST refuse a published executable whose informational version holds `.transcript` anywhere, so that no release carries the player's words to a file (T37).

## Secrets

The keys are kept by Windows (DATA-15), so the secret scan is the check that one never reached a commit (T24).

> **DEV-14** `[Voice]` The secret scan MUST find a key of each cloud service the app calls, which is checked when the service is chosen by scanning a made-up key of its shape in a throwaway repo outside the working copy, and a rule added to `.gitleaks.toml` where gitleaks' defaults miss it (T24).

## The Workflows on GitHub

GitHub Actions builds and tests each push to `main` and each pull request, and packs a release only when the developer starts it (ADR 0056, `docs/ci.md`). A workflow runs code that others wrote, its actions, with the repo's token, and in a public repo a fork's pull request runs it too, so what can run and what the token may do are kept small (T75).

> **DEV-19** `[Crew]` A workflow MUST run only on GitHub's hosted runners, never a self-hosted one, and MUST use only GitHub's own actions, those published under `actions/`, each pinned to a full commit SHA, so that a moved tag can't change what runs (T75). Another action is the developer's decision, as a package is.

> **DEV-20** `[Crew]` Every workflow MUST set `permissions: contents: read` for its whole run, and only a job that creates a draft release MAY be given `contents: write`. No workflow MAY run on `pull_request_target` or `workflow_run`, take a secret, keep the checkout's credentials, or restore a cache, and the build and test workflow MUST upload nothing, so that a fork's pull request runs with a token that can't write and no build is handed out (T75).

- **No cache**, since a cache a pull request saved could otherwise reach a later run. The packages are pinned by their lock files, whose restore is locked on a runner, and the tools by their SHA-256 anyway, so the cost is only a slower restore.
- **The repo's settings back the workflows**, and are set by the developer by hand: Actions limited to actions created by GitHub; the workflows' default token read-only; and approval required for the workflow runs of every outside contributor (`docs/ci.md` "The Repo's Settings").

## The Build Others Run

Written in full when publishing is planned.

> **DEV-11** `[Public]` A release build MUST be made from a tag, and published with its SHA-256 where its download is not, so that a tampered copy is told apart (T31).
