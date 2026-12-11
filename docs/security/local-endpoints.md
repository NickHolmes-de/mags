# Local Endpoints

What every channel the app opens on the PC must do: the overlay's, from `[Overlay]`, and the Stream Deck plugin's, from `[FrontEnds]`. The background app opens the pipe to the UI process (`docs/app-pipe.md`), and from `[Install]` a named event. A port on `127.0.0.1` is reachable by every process of every user on the PC and, through DNS rebinding and cross-site requests, by every web page in a browser. So a channel is reachable only by the player's own processes, and answers only to what it expects (`docs/security/README.md` "Principles"). Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `LOCAL`. The numbers LOCAL-1 to LOCAL-9 are retired. The threats these answer are T30, T33, T57, T62, T63 and T68, in `docs/security/threats-by-boundary.md`.

## The Overlay's Channel

The channel is a named pipe between the background app and the UI process, which holds the settings window, the report window and the overlay (ADR 0043, `docs/app-pipe.md`). The UI sends the settings' changes and actions over it, so it takes commands; anything that can open it, running as the player, can already write the settings file. How the pipe meets LOCAL-11:

- Its name is `Mags.BackgroundApp`, the same in every Windows session (`docs/app-pipe.md` "The Pipe"), which protects nothing by itself. It is created with `PipeOptions.CurrentUserOnly`, which gives it an access list of the player's account alone, and with `PipeOptions.FirstPipeInstance` and one instance, so that its creation fails if any process made a pipe of the name first. The app then runs without the pipe and logs it. A client opens it with `CurrentUserOnly` too, so that it refuses a pipe another account made.
- A message's length is above 0 and at most 64 KiB, checked before anything is allocated for it; a length outside it closes the connection.
- Each side's first message carries the protocol's version. A version that differs, a first message that is no hello, no hello within 5 seconds, or a message that breaks the protocol closes the connection with a reason.
- The next message is read only once the dispatcher has handled the last, so that a client can't make its queue grow without limit.
- No case of the protocol sends an action to the game, and nothing from a message is logged but a refused client's protocol version.
- The UI connects only while the game runs with the overlay on or one of its windows is open (`docs/overlay.md` "The Switch"), so between games another process of the player's can be the one client. It can ask for what the overlay and the report window are sent, the history and the report's pages among them, which a process running as the player can already read in the ledger's file and the app's memory (R1).

> **LOCAL-11** `[Overlay]` The channel between the background app and the UI process MUST be a named pipe whose access list admits only the player's account, created by the background app as the first instance of its name so that another process can't stand in for it, and MUST NOT be a port a web page can reach. It MUST bound a message's length, MUST close a connection whose protocol version differs, and MUST NOT take a command that sends an action to the game, which is LOCAL-10's (T33).

## The Overlay's and the Report Window's Messages

From Phase 3, the overlay and the report window send the app messages of their own (`docs/app-pipe.md` "The Overlay" and "The Report Window"): the overlay's switch and the silent mode, a panel's place, a typed question, a period of the report, and a label for an unplaced entry, which the ledger keeps as a later record. Any client of the pipe could send each, as it could the settings window's (T62, T68). None names a file, a program or an address, and LOCAL-13's rule on that holds for them.

- **A typed question** is the one that reaches beyond the PC, to the LLM's service. It is an exchange without actions (LOCAL-17, `docs/overlay.md` "Typed Questions"), so that LOCAL-11 holds: the pipe takes no command that acts in the game, and none that answers a confirmation a spoken command is waiting for.
- **A report** is worked out off the dispatcher, so that a client asking again and again would start work faster than it ends; one at a time keeps it bounded.

> **LOCAL-16** `[Overlay]` The background app MUST check each message the overlay and the report window send before it acts on it: a panel's place only for a panel the protocol names, one of the four corners and shares of the monitor from 0 to 1; a label only for a kind of entry the unplaced entries hold now and one of the answers its question offers, written as a later record (DATA-10); a period only all time or a month; an erase of one of Mags's notes only for a place from 0 to 9 and a text of 1 to 200 characters, erasing only while the note at that place reads so (DATA-32); and a switch only on or off. It MUST work out at most one report at a time, a later ask waiting for the one being worked out or replacing it (T62).

> **LOCAL-17** `[Overlay]` A typed question taken over the pipe MUST be at most 500 characters, a longer one refused. It MUST be an exchange offered no `game_action`, and its text MUST be matched against no fixed phrase, the app's own phrases and the confirmations included, so that it can neither send an action nor confirm one waiting. It MUST go to the service with the allow-list's fields alone (DATA-13), and MUST count against CLOUD-7's bound as a spoken exchange does (T68).

## The Settings Window's Actions

From the milestone The Settings, the window starts actions that reach beyond the background app (ADR 0052): the downloads of voice's files, the store of places' update in a child process, the mute key sent to the voice chat, the clips and the test speech, and a pick of a push-to-talk button. The background app runs each, on a message any client of the pipe could send. A client that opens the pipe runs with the player's full rights and could do each of these itself (R1), so what the pipe must not do is lend them to a process with less, or take an input that reaches further than the action needs (T62, T63).

- **Who opens it**: an app container, as a Store app or a browser's sandboxed renderer, is refused by an access list that names only the player's account, since its token passes only an entry for `ALL APPLICATION PACKAGES` or its own package; `PipeOptions.CurrentUserOnly` gives that list. A process of low integrity is kept from writing to it by the mandatory label Windows gives an object with none set, medium with no write up, so it can send no message and start no action. It can still open the pipe to read, which gives it nothing, since the app sends nothing before a client's hello, but holds the one connection until the hello's 5 seconds pass, again and again; that is accepted (R23).
- **The mute key**: only one the settings hold, which `MuteKeySetup` refuses when `ChatMute.Problem` finds it bound in the game or it is a picked push-to-talk button, so that sending it is no action in the game and LOCAL-11 holds, and never holds a button that opens the microphone.
- **The downloads**: only the files the code pins, by CLOUD-12.

> **LOCAL-13** `[Overlay]` The pipe's access list MUST NOT admit an app container, and its mandatory label MUST keep a process below the background app's integrity level from writing to it, so that a sandboxed process can send it nothing. The background app MUST take an action only as a typed message of the protocol, one at a time, and MUST check its input before it acts: a download only of the offer the app made, by the offer's ID, while what it offered is still what is missing (CLOUD-12); a mute key only one of F13 to F24 that `ChatMute.Problem` passes, bound to no action in the game and no picked push-to-talk button; a playback device and a microphone each only by an ID the devices the app listed then hold, or Windows' default; and a game folder only as GAME-21 says. A message MUST NOT name a file, a program or an address that the app runs, writes, deletes or fetches, the game's folder aside (T62).

> **LOCAL-14** `[Overlay]` The background app MUST start the store of places' update as its own executable, and the UI process as `MagsUI.exe` beside it, each by its full path in the folder the app runs from, never by a name Windows searches for, directly and never through a shell, with each argument given on its own, never joined into a command line by the app's code. The update MUST run with no window, its output MUST NOT reach the app's log, and its outcome MUST be taken from its exit code alone (T63). The UI is started so at each start of the game while the overlay is on, without the player's click.

## The Links the UI Opens

From The Settings, the About page opens the repository and its issues in the browser (`docs/app-ui.md` "The Settings Window"). Windows opens an address in whatever handles its scheme, so an address the UI took from a message, a file or the notices it shows could start a program. The page asks for a link by name (`AboutLink`), never by address, and the addresses are constants of the UI's code (`AboutLinks`).

> **LOCAL-15** `[Overlay]` The UI process MUST open in the browser only the fixed HTTPS addresses it is built with, chosen by a link's name and never by an address, and MUST NOT open one from a message, a file, the notices it shows or anything the player types (T62).

## The Named Event

From `[Install]`, the background app waits on a named event beside its mutex, `Local\Mags.Show` (ADR 0045). A second start with no arguments sets it, which opens the settings window. There is no event that quits the app (`docs/app-install.md` "Uninstalling"). An event carries no data, and Windows' `Local\` namespace holds it to the player's session.

> **LOCAL-12** `[Install]` The app's named event Show MUST be in the `Local\` namespace of the player's session, with the access list Windows gives a new object of the player's account, never widened or left with none. The background app MUST create it once it holds its mutex, and MUST NOT wait on it when it already existed, which another process made first: it then runs without the event and logs it, as it does without the pipe. It MUST do only what a click in the tray does: open the settings window (T57).

## The Stream Deck Plugin's Channel

Written in full when Phase 4 is planned.

> **LOCAL-10** `[FrontEnds]` The plugin's channel MUST meet LOCAL-11's rule on who can reach it, and MUST authenticate the plugin before it takes a command, since a command there sends actions to the game, which are then checked as GAME-11 checks a spoken one (T30).
