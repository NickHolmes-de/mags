# The Install and Its Updates

How the app is built into a release, installed, updated and uninstalled, with Velopack, per user and without elevation (ADR 0045), so that the developer can do each from this document alone. The background app's own running is `docs/app.md`. Where its files live, the data folder the install keeps apart, is `docs/app-files.md` "Where Its Files Live". The requirements are `docs/security/install-and-update.md`. The code is in `src/Backend/Mags/Install/`.

## Building a Release

**`pwsh scripts/publish.ps1`** publishes the two NativeAOT executables for `win-x64`, the background app's `Mags.exe` and the UI's `MagsUI.exe` (ADR 0043), into `artifacts/publish/`:

- **The version and commit are stamped on both** (`<version>+<sha>`, with `.dirty` after the commit when tracked files have uncommitted changes, as in every build's informational version), with no documentation or symbol files.
- **Beside them** go Avalonia's native DLLs and the pinned `whisper.cpp` and SQLite DLLs (ADR 0013, ADR 0031), downloaded into `artifacts/tools/` and checked by their release's SHA-256.
- **The privacy scan runs over each executable** (DEV-6).
- **`-Transcript`** publishes the developer's build that writes the transcript of each exchange, stamped `<version>+<sha>.transcript` (`docs/app-files.md` "The Transcript", DATA-30), which no release is packed from (DEV-18).
- **It exits** 0 when both published without a warning and the scan passed, 1 when it failed or warned (an AOT or trim warning included) or the scan found something or could not run, and 2 when the C++ build tools are missing. NativeAOT needs them: "Desktop development with C++" in Visual Studio's installer.

`pwsh scripts/pack.ps1` builds a release from the committed code:

1. **Raise the patch number** of `<Version>` in `Directory.Build.props` for each release, as `0.4.0` to `0.4.1`, and commit it. The minor number stays the milestone's (`CLAUDE.md` "Working Conventions"). The script refuses a version that isn't above the latest release in `artifacts/releases/`, and a tree with any change not committed, untracked files included, so that every package is the code of one commit.
2. **Run `pwsh scripts/pack.ps1`.** It runs `scripts/publish.ps1`, with its privacy scan of each executable, then `vpk pack` 1.2.161, the local tool `.config/dotnet-tools.json` pins, after checking its package's SHA-256, into `artifacts/releases/`. Then it scans every file the pack wrote, and the full package entry by entry. A pack or a scan that fails keeps none of the release's files. It exits 0 when the release was packed and passed every scan, 1 when it refused or something failed, and 2 when the C++ build tools are missing, as the publish says, or git or the SDK can't run.

**The third-party notices**, `THIRD-PARTY-NOTICES.txt` at the repository's root, go beside the executables in every build and publish (`MagsUI.csproj`), the one documentation file shipped, so the package carries them, and `scripts/publish.ps1` fails when they are missing. About shows them (`docs/app-ui.md` "The Settings Window"). They hold each licence's text for what the app ships and what it downloads on the player's consent, each section naming the component, its version and where the text was taken from: its release at the pinned version, or the package's own notices in the NuGet cache. SkiaSharp's and .NET's own third-party notices are included whole, for what each builds in. A component added, or moved to another version, has its section added or taken again from that version's release, and its line on About's thank-you list.

The package's version is `<Version>`, three parts with no build metadata. The commit stays in the executables' informational version (`0.4.1+<sha>`). The pack ID is `MagsApp` and its title "Mags".

**What `artifacts/releases/` holds**, which is never committed:

- `MagsApp-win-Setup.exe`, the installer of the latest release.
- `MagsApp-<version>-full.nupkg`, each release's full package.
- `MagsApp-<version>-delta.nupkg`, from the second release on: what changed since the release before it.
- `releases.win.json`, the feed's file, which lists the packages with their sizes and SHA-256s; `assets.win.json` and `RELEASES`, Velopack's other lists.

`vpk` reads the folder's earlier full packages to make each delta, so the folder is kept from one release to the next. It is the developer's feed, or the one they copy from ("Updates").

### The Release Workflow

`.github/workflows/release.yml` packs a release on one of GitHub's hosted Windows runners and creates it as a draft release (ADR 0056). What it may run and what its token may do are `docs/security/development.md` "The Workflows on GitHub".

**Starting it**, which only the developer can, since only those with write access can:

1. Raise the patch number of `<Version>`, commit it and push it, and wait for CI's run on that commit to pass (`docs/ci.md`), since the release workflow doesn't run the tests.
2. Start "Release" on `main`, from the repo's Actions tab ("Run workflow") or with `gh workflow run release.yml --ref main`. Started from another branch, it does nothing, so that a release is always `main`'s code.

**What it does**, in one job, the only one in the repo whose token may write:

- **It packs with `scripts/pack.ps1 -Runner`**, from a clean checkout with the SDK `global.json` pins. The script refuses `-Runner` anywhere but on a GitHub-hosted runner. Every check of the pack still runs, the clean tree, `vpk`'s SHA-256 and the transcript's refusal (DEV-15, DEV-17, DEV-18), but not the privacy scans, which bind only a build on the developer's PC (DEV-6, DEV-16), and `scripts/publish.ps1 -Runner` skips its own in the same way.
- **The order of releases is GitHub's**, drafts included: the version must be above the latest release tagged `v` and three parts. The script downloads that release's full package into `artifacts/releases/` with `gh`, and refuses it unless it matches that release's `SHA256SUMS.txt`, so that `vpk` makes the delta from it. A draft kept counts too, so the delta is from it, not from the latest published release.
- **The token is in the job, so the build is kept from it as far as a script can**: `scripts/pack.ps1` lists and downloads with `gh` before it builds anything, then takes the token, and the paths of the runner's files that set a later step's environment and `PATH`, out of its environment, and the step that creates the draft loads no profile. What the build runs can still reach the token by a way the script can't close, such as writing to those files by a path it guesses (#749).
- **It creates the draft** with `gh release create --draft`, titled "Mags <version>" and tagged `v<version>` against the commit packed. It holds the installer, the new full package, the delta, the feed's files (`releases.win.json`, `assets.win.json` and `RELEASES`) and `SHA256SUMS.txt`, each of their SHA-256s (DEV-11's second half: the first, a build from a tag, is `[Public]`'s). The earlier release's package it downloaded is not among them, though the feed's files list it, as `vpk` lists every package in the folder: it stays in its own release. How a feed on GitHub's releases reads that is publishing's decision (ADR 0045).
- **Nothing else is uploaded and nothing is cached**, so the draft is the one place the package is.

**The draft** is seen only by those with write access to the repo, which is the developer alone, and its tag is created only when it is published. Download it with `gh release download v<version>` to try it, as from `artifacts/releases/` ("Updates"). Then:

- **Publishing it** is the developer's own click on the release's page, and it is the `[Public]` decision (`docs/brief.md` "Phases"), not this workflow's: it makes the package and its tag public.
- **Deleting it** (`gh release delete v<version>`) frees its version. A draft kept counts in the order of releases, so the next run must be above it.

The releases on GitHub and `artifacts/releases/` on the developer's PC are two orders apart: each pack is above the latest of its own, and a delta is made only within one.

## The Install

**Installing**: run `MagsApp-win-Setup.exe`. It needs no administrator, except for the runtime below.

- **Windows 11 24H2** (build 26100) or later: the installer refuses an older Windows (`--runtime win10.0.26100-x64`), on which the background app would show a console window that stays open (#39).
- **The Visual C++ runtime**: the installer installs Microsoft's runtime when it is missing (`--framework vcredist143-x64`), which Windows asks an administrator to allow, so that voice's `whisper.cpp` DLLs load on a PC the game's installer hasn't prepared.
- **What it makes**: the install folder, `%LOCALAPPDATA%\MagsApp`, with the app's files in `current\`, Velopack's `Update.exe` and the full package in `packages\`; one shortcut, "Mags", in the Start menu's root, and none on the desktop; and an entry "Mags" in Windows' installed apps. Then it starts the app, whose first start writes the Run key with `current\Mags.exe` (`docs/app.md` "The Process"). That path stays the same across updates.
- **The Start menu's shortcut** starts the background app, or, when it runs, opens its settings window (`docs/app.md` "The Process").
- **The console commands are not on the `PATH`**: they are the developer's (`docs/app-commands.md`), run as `%LOCALAPPDATA%\MagsApp\current\Mags.exe` with the command, and the settings window and the report window are the player's way.
- **Unsigned for now**: a package built on the developer's PC carries no mark of the web, so SmartScreen doesn't stop it. Signing is decided with publishing (ADR 0045).

**How the app takes part:**

- **The install folder is apart from the data folder**, `%LOCALAPPDATA%\Mags` (`docs/app-files.md` "Where Its Files Live"), so that an update replaces only `current\` and an uninstall deletes only `MagsApp`.
- **Velopack's start is the first line of the background executable's `Main`** (`Installer.Run`), before the single instance's mutex: a start with one of Velopack's hook arguments (`--veloapp-install`, `--veloapp-updated`, `--veloapp-obsolete`, `--veloapp-uninstall`, with a version) runs that hook and exits, so that the app never starts for it. Any other start goes on, and so does one whose Velopack start fails, unlogged since the log is not open yet, so that a fault in the install never stops the recording. `SetAutoApplyOnStartup(false)` is set, so that Velopack never applies an update at the start, and only the app decides when one is (INSTALL-11). `MagsUI.exe` doesn't call Velopack: only the background app starts it.
- **Velopack finds the install through a locator of the app's own** (`InstalledLocator`), in place of its Windows locator, which always writes a log file of its own under the local application data. The app's logs nowhere, takes no logger Velopack adds, and Velopack is given a logger that drops everything, so that Velopack's library logs nothing in the app's process (INSTALL-12): its start runs before the app's log is open, and the uninstall hook must not write into the data folder. It knows only ADR 0045's layout: the executable in `current\`, Velopack's manifest `sq.version` beside it, and `Update.exe` in the install's root. Anywhere else, as for a copy run from `artifacts/publish/`, it finds no install, and Velopack does nothing. It keeps no staged ID, so that nothing links one check of a feed to the next (INSTALL-13).
- **The folders' guard** (`InstallFolders`, INSTALL-2): once the background app holds its mutex, and before it moves the old folder or opens its log, it works out the install's root: the parent of its executable's folder when that folder is named `current`, and otherwise the executable's folder. If the data folder is that root, is inside it, or holds it, the app shows a message box that says why, with no path, and exits with code 1, so that a changed pack ID can never put the ledger where an uninstall would delete it, and the refusal is never written into the folder it refuses. A console command checks the same before it moves or writes anything, and says it on its error stream. The paths are compared as Windows gives them, without resolving links or short names (#577).
- **Velopack adds about 0.2 MB to `Mags.exe`**, since most of what it brings, `HttpClient`, the app already holds.

## Updates

The background app looks for an update at the feed the settings name, `updateFeed`, downloads it in the background, and applies it only while the game isn't running (`docs/security/install-and-update.md` "The Update Feed"). The code is `Updater` and the classes beside it, and the apply's rules are `BackgroundApp`'s.

**Pointing the app at a feed**: set `updateFeed` in `settings.json` in the data folder (`docs/app-files.md` "The Settings") to the full path of `artifacts/releases/`, or of a folder copied whole from it, with each backslash doubled in the JSON, as `"updateFeed": "D:\\Mags\\releases"`. No window sets it yet. The app reads the file again when it changes, and looks at its next start or the game's next stop. To see an update at once: build a release above the installed one, close the game, and quit and start the app again.

- **The feed** is a folder's full path or an HTTPS address, with none by default. With none, the app never looks (INSTALL-6). Anything with `://` is an address, and one that is not HTTPS, or that holds a user name or password, is refused with no request made; a folder that is not a full path is refused too. A refused feed is a line of its own in the tray's tooltip and menu, "Update feed: not HTTPS", "Update feed: holds a password" or "Update feed: not a full path", until a look finds the setting changed (INSTALL-7).
- **When**: at the app's start, once the detection's first check finds the game not running, and each time the game stops. A look still running when the game starts is cancelled, the check of a package's hash included, and none starts while one runs or once the shutdown has begun: its first step ends the look, after the detection, and the app waits up to 2 s for it to end before it frees the downloader (`Updater.EndWait`). A look that fails is not tried again before the next start or stop (INSTALL-8). The setting is the one the app holds then, which it reads again as voice loads and when the file changes.
- **Only an install looks**: the install's pack ID and version come from Velopack's manifest through `InstalledLocator` ("The Install"), so that a copy run from `artifacts/publish/` never looks.
- **Velopack's `UpdateManager` does the work**, through a source of the app's own built from the setting alone (`FeedSource`), and, for an address, a downloader of the app's own (`FeedDownloader`):
  - The feed's file, `releases.win.json`, is read up to 1 MiB (`FeedSource.FeedFileLimit`), from a folder or an address, and nothing else in a folder is read.
  - Only entries the app takes reach Velopack (`UpdateChecks.IsAcceptable`): a full package or a delta, of the install's own pack ID, with a size, a SHA-256, and a package's plain file name, so that every download comes from the feed's own folder or address and lands in the install's `packages\`. The log counts the entries refused.
  - A package is written no further than the size its entry gives, and what was written is deleted on a refusal or a failure.
  - Every address, the first and each one a redirect names, must be HTTPS before it is requested, at most 5 redirects are followed, Windows' certificate checks stay as they are, and no cookie, decompression or header of the app's own is used. A host that gives no headers, or no bytes of a body, for 60 s fails the look (`FeedDownloader.DefaultStall`), so that a look always ends, however long a download takes.
- **The checks Velopack lacks** are made before it moves a package into place (`CheckedUpdateManager`, INSTALL-9, INSTALL-10): each package and delta against its entry's size and SHA-256, and a package rebuilt from deltas against the full release's. A delta or a rebuilt package that differs makes Velopack download the full package instead, which must match too. Once the download ends, the package in `packages\` is checked again, since Velopack takes one already there unchecked, and deleted when it differs. Only a version above the installed one is taken.
- **The update downloaded** is kept in `packages\`, as Velopack keeps it, and `Updater.Downloaded` names it for the apply.
- **Applying it**, only while the game isn't running (INSTALL-11), in one of two ways:
  - **At the app's start**: when the look the detection's first check starts ends with an update downloaded, whether newly or one a past run left in `packages\` and the look checked again, the game still isn't running and no UI is running, the app applies it. A UI that outlived the background app holds its mutex, `Local\MagsUI` (`docs/app-ui.md`), and may be in use, so the start then leaves the update to the tray. An update a later look, at a game's stop, downloads is never applied unasked.
  - **From the tray**: the item "Update to <version>", shown while an update is downloaded, the game isn't running, no look runs and none is being applied (`docs/app.md` "The Tray Icon").
- **How it is applied** (`BackgroundApp.BeginApply`): a connected UI, and one that connects during the wait, is sent `closeUi` (`docs/app-ui.md`), and the UI's mutex is waited for, off the dispatcher, for at most 10 s (`BackgroundApp.UiCloseWait`). No UI is started meanwhile. Then the package in `packages\` is checked again against the feed's size and SHA-256, and deleted and forgotten when it differs (`Updater.ReadyApplyAsync`, INSTALL-9); no look starts from then on. Back on the dispatcher, with the game still not running, Velopack's `Update.exe` is started, as `WaitExitThenApplyUpdates` starts it (`Updater.StartApply`), with Velopack's own window, which waits up to 60 s for the app's process to exit, then applies the update and starts the app again with no arguments. The app shuts down as at "Quit" (`docs/app.md` "Shutting Down"). A UI that doesn't end in the wait, a package that differs, a game that started, or an `Update.exe` that can't be started gives the apply up, logged, and the tray offers the update again, unless it was deleted. So an update never stops a session, and a UI never outlives the app it belongs to.
- **The log** says that a look began, at the feed's folder or its address, what it found, the version downloaded, and why an update was refused, in the app's own words, with no path or address; any other exception, Velopack's included, by its type and method (INSTALL-12, DATA-6).

## Uninstalling

Uninstall "Mags" from Windows' installed apps (Settings, Apps, Installed apps).

- **What is removed**: the whole install folder, `%LOCALAPPDATA%\MagsApp`, with `current\`, `packages\` and `Update.exe`; the Start menu's shortcut; the installed apps' entry; and the Run key's value when it names this install.
- **What stays**: the player's data, in `%LOCALAPPDATA%\Mags` (`docs/app-files.md` "Where Its Files Live"): the ledger, the settings, the logs, voice's models and the universe's files. They outlive a reinstall, and taking them away is the player's to do by hand. Also left: the Anthropic key in Windows' Credential Manager, as `Mags/anthropic`; the lines that Game Telemetry's "Switch on" appended to the game's `user.cfg`, and the user's variable it set (`docs/telemetry.md` "The Setup Check"); and Velopack's own logs in `%LOCALAPPDATA%\velopack\`, `velopack.log` from the installer and `velopack_MagsApp.log` from `Update.exe`, which name the account's folders and are never to be shared (`docs/security/threat-model.md` R21).
- **Removing the data by hand**: before uninstalling, run `Mags.exe key remove anthropic` from `current\` (`docs/app-commands.md`), or afterwards `cmdkey /delete:Mags/anthropic`. Then, with the app gone, delete the folder `%LOCALAPPDATA%\Mags`.

**The force-stop and the uninstall hook**: before Velopack deletes the install folder, it force-stops every process running from it, the background app included, as a crash would, and then runs the app's uninstall hook. So the app's shutdown doesn't run: the batch of records not yet written, seconds of play, is lost, and at most one torn record is left, which the next load sets aside (INSTALL-4, DATA-9). Velopack runs no hook before the force-stop, in 1.2.161 or on its main branch, so this is accepted (R22): a kill loses what a crash loses, and the player uninstalls rarely, and seldom during play. A copy running from elsewhere ("A Copy Beside an Install") is left running.

- **Not taken over**: Windows' uninstall entry could be rewritten to run `Mags.exe` first, to quit the app before `Update.exe --uninstall`. That edits an entry Velopack owns and writes again, so it would break whenever Velopack changes how it writes it, for seconds of records at a rare moment.
- **No event quits the app**: the hook can't reach the installed app before the force-stop, so a Quit would only stop a copy beside the install for nothing, and would keep an event another process could set to stop the recording (T57). The background app keeps only `Local\Mags.Show` (`docs/app.md` "The Process").
- **A later Velopack** that runs a hook before the force-stop would let the hook quit the app first, a change made here when one exists.

The hook (`UninstallHook`, INSTALL-5) runs with no UI, and Velopack waits for it for at most 60 seconds. It opens no log and writes nothing into the data folder (INSTALL-3). It deletes the Run key's value when it names this install's executable, in quotes or not and in any case, so that Windows doesn't start a missing executable at the next logon. A value that names another copy, as one run from `artifacts/publish/`, is left, as is a key that can't be read or changed.

## A Copy Beside an Install

A copy the developer runs from `artifacts/publish/`, or a build's output, beside an installed one:

- **They share the data folder**, `%LOCALAPPDATA%\Mags`, and so the ledger, the settings and the log.
- **They share the single instance**, `Local\Mags.BackgroundApp`: only one runs at a time. Starting the other while one runs opens the running one's settings window and exits (`docs/app.md` "The Process"). To switch, quit the one that runs first.
- **The Run key names whichever started last** with "Start with Windows" on, since each start with the choice on writes the key again when it names another path. Uninstalling the installed copy deletes the key only when it names the install, and leaves one that names the other copy.
- **A copy published with `-Transcript`** writes `transcript.jsonl` in the shared folder (`docs/app-files.md` "The Transcript", which #649 builds); the installed copy never does, since no release is packed with it (DEV-18).
- **Only the installed copy looks for updates and applies them** ("Updates"). The other finds no install, and Velopack does nothing in it.
- **Uninstalling stops only the installed copy**, since Velopack force-stops the processes running from the install folder.
- **On Windows before 11 24H2**, the copy from `artifacts/publish/` shows the console window of #39, which the installer's minimum Windows keeps from an installed copy.
