# The Game

What the app may do to the game, what CIG's terms say about it, and how it treats what it reads from it. Nothing touches the game's process, so that Easy Anti-Cheat has nothing to object to (`CLAUDE.md` "Ground Rules"), and the telemetry and `Game.log` are input from outside the app, which a patch can change at any time, so they are bounded and checked. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `GAME`. The threats these answer are T1 to T6 and T12, from `[Voice]` T7, T8 and T41, and from `[Overlay]` T34, T63, T65, T67, T69, T71, T72 and T73, in `docs/security/threats-by-boundary.md`.

## CIG's Terms

What CIG's published terms say about a tool like this app, as read on 29 November 2026 from the Terms of Service ("last updated and effective as of October 30, 2026", `robertsspaceindustries.com/tos`) and the EULA ("International 1.0", February 2015, `robertsspaceindustries.com/eula`). CIG has published no statement on voice-command tools, on tools that read `Game.log`, or on the local telemetry service, which it has not documented (`docs/telemetry.md`). A patch to either document is a reason to read them again.

What they forbid that bears on the app:

- **Macro and automation software.** The Terms of Service, Section IV, forbid using "“auto” software programs, “macro” software programs or other “cheat utility” software", and "automated measures like “bots”". The EULA, Section I, forbids "automation software (bots), hacks, mods or any other unauthorized third party software designed to modify the Game experience and/or give you an advantage over other players". Neither defines a macro.
- **Collecting information from the game.** The EULA, Section I, forbids "any unauthorized third party software that intercepts, “mines”, or otherwise collects information from or through the Game", naming software that reads the game's memory as its example, "provided, however, that RSII may, at its sole and absolute discretion, allow the use of certain third party user interfaces".
- **Unapproved tools and reverse engineering.** Both forbid any connection "using programs or tools not expressly approved", and reverse engineering, decompiling or disassembling the game. The EULA forbids modifying the game client's files "in any way not expressly authorized".

What they allow: nothing named. Nothing in them approves a tool, and the one exception, "certain third party user interfaces", is at CIG's discretion, with no list. Voice-command tools and `Game.log` readers are in wide use, with profiles for them shared on CIG's own Community Hub and no action from CIG that is known. That is tolerance, not approval.

What it means for the app:

- **Reading the game** (Phase 1): the app reads only what the game writes for the player (`Game.log`) or serves on the player's own PC once they switch it on (the telemetry), reads the telemetry definitions, the default bindings and, on the player's command, the places (`docs/locations.md` "The Store") out of the game's files as data, and never reads its memory (GAME-2), changes its files (GAME-4) or reads an entry of the archive that CIG encrypted (GAME-18). The developer decided on #150 to go on, for their own use, without CIG's approval in writing, since the app does nothing the EULA names as its example and reads only what the game gives the player.
- **Sending actions** (Phase 2): spoken commands send key presses, which the ban on macro software may cover. The developer decided on #149 to go on, for their own use, with each command mapped one to one to a game action (GAME-15), so that the app never plays many inputs for one, which is what "macro" most plausibly means. One utterance may hold several commands, as "deploy the gear and enable VTOL" holds two, each carried out as its own.
- **Callouts, debriefs and answers** only speak to the player and send nothing to the game, so the terms do not bear on them.
- **A window over the game** (Phase 3): see "A Window Over the Game" below.
- **Before publishing**, CIG's support is asked in writing about reading the game, sending actions and the overlay, and about each player's copy of the app reading their own archive for the places (`docs/locations.md`), since other players would carry the risk.

### A Window Over the Game

What CIG and Easy Anti-Cheat have published about a third-party window over the game, as read on 7 December 2026, for the overlay GAME-14 describes: a window of its own process, transparent, kept on top, letting every click through, never taking the focus, and drawing nothing into the game.

- **CIG's Terms of Service** (`robertsspaceindustries.com/tos`, effective 30 October 2026): no overlay, and no anti-cheat, is mentioned. The nearest text is Section IV's ban on "“auto” software programs, “macro” software programs or other “cheat utility” software" and on "any connection using programs or tools not expressly approved by RSI". The overlay makes no connection to CIG's services and neither automates nor cheats.
- **CIG's EULA**: no overlay is mentioned. Its one exception, "certain third party user interfaces", allowed at RSII's "sole and absolute discretion", is the only text that could name one, and CIG publishes no list ("CIG's Terms" above).
- **CIG on Spectrum**: the one statement on third-party tools found is "An Update on Cheating and Exploiting" by the lead community manager (`robertsspaceindustries.com/spectrum/community/SC/forum/1/thread/cheating-exploits-update/8115638`, July 2025). Its body would not load, so it was read only as PCGamesN quotes it (`pcgamesn.com/star-citizen/ban-wave-increased-cheating`): "Historically, we've taken a more relaxed approach to third-party tools … allowing space for community-driven efforts like localization, VR integrations, and other creative contributions", and "we'll be tightening our anti-cheat measures". It names no overlay, and says neither which tools are allowed nor which the tightening targets.
- **RSI's support knowledge base**: not read. Its Easy Anti-Cheat articles (`support.robertsspaceindustries.com/hc/en-us/articles/4412276152343` and `…/360000148648`) and its search refused every automated fetch.
- **Easy Anti-Cheat**: its documentation, read by the developer in a browser, says nothing that bears on a window of another process over the game. No automated fetch could read it.
- **Tolerance seen**: an external overlay that claims "Zero injection or hooking" is shared on CIG's own Community Hub (`robertsspaceindustries.com/community-hub/post/star-citizen-overlay-sc-overlay-3AXlXGcMOw47c`), by a player, with no reply from CIG that could be read. As with voice-command tools, that is tolerance, not approval.

What it means for the overlay: nothing read objects to a window of its own process that draws nothing into the game, and nothing read approves one. The developer decided on #32 to build the overlay, for their own use, as long as it touches nothing of the game's process (GAME-1, GAME-2, GAME-14), and accepted what remains as a risk (R18 in `docs/security/threat-model.md`). The report window stays usable on its own, so that the overlay can be turned off at once if the stance changes.

The overlay's interactive mode (GAME-24, `docs/overlay.md` "The Modes") takes the focus only while the player has opened it, which is what switching to any other window does. It reads nothing of the game, and sends nothing to it. What was read above is no less true of it. CIG's support is asked about it with the overlay before publishing.

## Nothing Touches the Game

> **GAME-1** `[Ledger]` The app MUST NOT open the game's process with any access right but `PROCESS_QUERY_LIMITED_INFORMATION` and `SYNCHRONIZE` (T6).

> **GAME-2** `[Ledger]` The app MUST NOT read or write the game's memory, load anything into its process, hook it, or install a driver (T6).

> **GAME-3** `[Ledger]` The app MUST open the game's files (`Game.log`, and the archive the bindings and the places come from) read-only, sharing read, write and delete, so that the game's writes, its log's rotation and a patch are never blocked (T5, T6).

> **GAME-4** `[Ledger]` The app MUST NOT write into the game's installation folder or its user folder, with one exception: on the player's command, it MAY append the telemetry lines that are missing to the channel's `user.cfg`, creating the file when it is missing, and MUST NOT change or remove a line already there (T5, T6). `user.cfg` is the player's own file, which the game reads at its start and which is the documented way to switch the service on.

> **GAME-18** `[Ledger]` The archive reader MUST refuse to read an entry of the game's archive that is marked as encrypted, and the app MUST NOT hold a key that decrypts one or read one by any other means (T6). CIG chose to encrypt those entries, which says "not this".

## The Game's Folder

The app finds the game's folder from its running process, and the player may name it in the settings for when Windows refuses the process's path (`docs/game.md`): from `[Overlay]` in the settings window's General page, which sends it over the pipe (`docs/app-pipe.md` "The Settings"). The app tails `Game.log` there and the store of places' update reads `Data.p4k` from it. A folder on another host makes Windows sign in to that host with the player's account as the file is opened, which hands it a hash of their password (T63).

> **GAME-21** `[Overlay]` A game folder the app takes from the settings, whether the settings window or the file set it, MUST be an absolute path on a drive of the PC that Windows reports as fixed or removable, never a network drive, a UNC path (`\\host\share`) or a device path (`\\?\`, `\\.\`), both as given and as Windows resolves it through every link and junction, and MUST be checked before the app opens a file in it or hands it to a child process; one that fails MUST be refused, and the player told, naming no path (T63). A link on a local drive can point to another host, so the path as given is not enough.

## The Telemetry

> **GAME-5** `[Ledger]` The telemetry client MUST connect only to `127.0.0.1`, and only while the game's process runs (T1, T6).

> **GAME-6** `[Ledger]` The telemetry client MUST refuse a message larger than a bound it names, set well above the largest message recorded (T2).

> **GAME-7** `[Ledger]` A refused or unreadable message MUST end only its connection, which is retried with a growing wait, never the app (T2).

## `Game.log`

> **GAME-8** `[Ledger]` The `Game.log` reader MUST bound the length of a line it holds, and treat a longer line, or one that is not valid UTF-8, as unrecognised (T4).

> **GAME-9** `[Ledger]` The `Game.log` reader MUST notice the file truncated or replaced, and read the new file from its start (T4).

## What Is Not Recognised

> **GAME-10** `[Ledger]` A telemetry field or a `Game.log` line the app does not recognise MUST be skipped and counted, never guessed at, so that a patch can't make the ledger record a value it misread (T2, T3, T4).

## Text From the Game

Locations, contract titles, factions and, on 5.0, other players' names come from the game, and some of that text was chosen by other players. GAME-13 cleans all of it; GAME-16 keeps an action from following only the text that another player or an outside party can write ("Acting in the Game").

> **GAME-13** `[Ledger]` The console report, and every console command that prints text from the game or a file any program could have written (a store of places, the telemetry's fields, the game's action names, an error's message), MUST replace every control character (Unicode category Cc: U+0000 to U+001F and U+007F to U+009F, which hold the escape character and the C1 controls), the line and paragraph separators (U+2028, U+2029), the bidirectional controls (U+061C, U+200E, U+200F, U+202A to U+202E, U+2066 to U+2069) and the invisible format characters (U+200B to U+200D, U+2060 to U+2064, U+FFF9 to U+FFFB) in text from the game before it writes it, so that the text can't move the cursor, rewrite the screen, set the clipboard, or hide or reorder what is shown (T12). None of these belongs in a location, a title, a faction, a build's fields or an action's name.

## The Overlay

The overlay as `docs/overlay.md` describes it: panels, each a window of the UI process, transparent and kept on top of the game, shown only while the game or the overlay is in front, and fed by the background app over the pipe. With its switch on, the background app starts the UI as it finds the game and sends it the game's process ID, which the UI only compares with the front window's. The UI never opens the game's process; the background app's handle, under GAME-1, is the only one the app holds.

The overlay has an interactive mode, which the player opens and closes with the overlay's hotkey, and in which it takes the mouse and the keyboard as any window the player switches to does (`docs/overlay.md` "The Modes"). Outside it, the overlay lets every click through and never takes the focus. While the mode is open, a backdrop over the game's monitor takes every click beside a panel, and the game loses its input, as on Alt+Tab; nothing reaches the game's process either way. A question typed in the mode reaches the LLM over the pipe, so the overlay shows the LLM's words as well as the game's, and the report window shows the names of factions, stops and ships.

What the app does with the game's window is what Windows' window manager does at a switch of windows: it learns which window is in front, and, as the hotkey closes the mode, makes the window that was in front the front again. Neither loads anything into the game's process or reads anything of it (T6, T34). Watching the front window means a notification for every process, so it reads only what tells the game's window and the overlay's apart (T72).

> **GAME-14** `[Overlay]` The overlay MUST be windows of the UI process that draw nothing into the game's window, its frames or its process, and send nothing to the game. The UI process MUST NOT open the game's process; it MAY compare a window's process ID with the game's, which the background app sends it. Outside the interactive mode (GAME-24), each window of the overlay MUST let every click through, MUST be shown without being activated and MUST NOT take the focus, and MUST be shown only while the game's window or one of the overlay's own is the foreground window, so that it never covers a window the player switched to (T6, T34, T67, T71).

> **GAME-23** `[Overlay]` The UI process MUST learn which window is in front only through `SetWinEventHook` for `EVENT_SYSTEM_FOREGROUND` with `WINEVENT_OUTOFCONTEXT`, which loads nothing into any process, and `GetForegroundWindow`. Of the foreground window it MUST read only its process ID (`GetWindowThreadProcessId`) and its monitor (`MonitorFromWindow`), never its title, its class, its contents or its program's name or path, MUST keep only whether it is the game's or one of the overlay's own and the game's monitor, and while the interactive mode is open the handle of the window that was in front as it opened, which GAME-24 makes the foreground window again, and MUST NOT log anything of it (T34, T72).

> **GAME-24** `[Overlay]` The overlay MUST enter its interactive mode only on the player's press of the overlay's hotkey while the overlay is shown, never on its own or on any other message; a press while it is not shown MUST do nothing. The background app MUST pass the right to take the foreground (`AllowSetForegroundWindow`) only on a press of the hotkey while the overlay's switch is on and the game runs, and only to the UI process it started itself, while that process is the pipe's client (`GetNamedPipeClientProcessId`), never to another client. In the mode, a click on no panel MUST be taken by the overlay and never reach the game. The mode MUST close at the next press of the hotkey, making the window that was the foreground window as it opened the foreground window again if it still exists; as another window takes the foreground, leaving that window in front; as the game stops; and as the UI's link to the background app ends. As it closes, every window of the overlay MUST let clicks through and stop taking the focus again (T34, T73).

> **GAME-22** `[Overlay]` The UI process MUST replace GAME-13's characters in every text it did not write itself (text from the game, the LLM's text, the lines of the history and the names in a report) before the overlay or the report window shows it, so that the text can't hide or reorder what they show (T69).

## The Settings and Report Windows

The settings window, built in the milestone The Settings (ADR 0052), opens by itself at the first start, and the background app registers the overlay's hotkey, the first key it takes from every other program. A registered combination never reaches another program, and the game, which blocks registered hotkeys while it has the focus, sees it as any key, the app reading its press through Raw Input; so one bound there would take that action from the player outside the game, and act twice in it (T65, T67). From Phase 3, the report window opens from the tray as the settings window does, and the same rule keeps it from taking the game's input as it opens (`docs/report-window.md`).

> **GAME-19** `[Overlay]` The overlay's hotkey MUST be none by default. The background app MUST refuse a combination bound to an action in the game's bindings (`docs/bindings.md` "The Merge"), naming the action, and one `RegisterHotKey` refuses since another program holds it, and MUST keep only a combination it registered. It MUST check the registered combination again each time it reads the bindings, the player's own file as the game starts among them, since the defaults it checks against while the game is not running may lack the player's binding; a combination then found bound MUST be unregistered and the player told, naming the action (T65).

> **GAME-20** `[Overlay]` A settings window or a report window MUST NOT be activated or take the focus as it opens while the game's window is the foreground window, whether the first start, the named event or a click opened it, and a control that starts an action or gives consent MUST NOT hold the focus as a page opens, nor be a page's default button, so that a key meant for the game neither stops reaching it nor presses a control (T67).

## Acting in the Game

The app acts only on a command the player spoke, and the LLM's choice of an action is untrusted input, checked before it is carried out (`docs/security/README.md` "Principles"). Voice designs these: the fixed phrases, the confirmation and its time-out (`docs/voice-commands.md`), and the LLM's tools (`docs/voice-llm-views.md` "The Game's Actions as Tools").

> **GAME-11** `[Voice]` The app MUST send an action only in answer to a command the player spoke while holding push-to-talk; an action the LLM chose only once the code has found it among the actions that request offered; and a destructive action only once the player has confirmed it by a fixed confirmation phrase, recognised on the PC in a new push-to-talk utterance within the time-out `docs/voice.md` names, never by the LLM's judgement (T7).

> **GAME-12** `[Voice]` The app MUST send an action's scan codes only while the game's window is the foreground window, checked before the action's first press; an action whose check fails MUST NOT be sent, and the player is told; and every key the app presses MUST be released, even when the focus moves during the action (T8).

> **GAME-15** `[Voice]` Each command the player speaks MUST map to exactly one game action, sent as the presses of that action's binding and nothing more: never a sequence of actions the app times, never repeated without a new command, never on the app's own judgement. An utterance MAY hold several commands, and each is then carried out as its own, in the order spoken (T6, T41, #149).

> **GAME-16** `[Voice]` An action the LLM chose MUST NOT be carried out from an exchange that any text from the game has entered, whether through its prompt or through a query's result, so that text other players chose can never steer an action (T7). Text from the game, here, is text that another player or an outside party can write: a player's name, a ship's name a player gave it, an organisation's name, a contract's title, and every name from a source others write, UEX's among them (CLOUD-20). The records the extraction reads from the player's own `Data.p4k` (the names, types and other records of ships, components, items and places in the universe's file) are the app's reference data, not text from the game, since the game's developers write them and never another player, and a spoken command that named a ship or a part was refused for no harm T7 names. So the names' line (`docs/voice-llm.md` "One Exchange") and the briefing's place, entry and ship (`docs/voice-llm-briefing.md` "Where and the Ship"), each built only from those records or a ship's class in the code's fixed form and cleaned under GAME-13 all the same, stop no action, and no name from a source others write, nor a name a player gave a ship, is ever added to either. Mags's last answer, carried under DATA-31, stops none either, since it is carried only from an exchange that called no query, whose text the model wrote from the player's words and those records alone, or is a remark of his at a moment, whose exchange offered no tool and carried only the briefing and the moment's fixed line; nor do Mags's notes on the player, kept under DATA-32 only from such an exchange, though every later exchange carries them (T74). An exchange that called a query carries out no action, whatever its result holds, since the ledger holds contract titles and the code does not trace each value of a result to its source, and a join can mix the ledger's text with the universe's: an exchange that needs the ledger answers the player and sends nothing to the game.

> **GAME-17** `[Voice]` One utterance MUST lead to at most three actions, however many the LLM chooses; the rest are not sent, and the player is told (T41). "Deploy the gear and enable VTOL" holds two, and three leaves room, while more in one breath is the sequence GAME-15 forbids.
