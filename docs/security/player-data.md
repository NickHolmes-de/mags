# The Player's Data

Where the player's data is kept, what of it is kept, what the app's log may hold, how the ledger survives a crash, the overlay's history, and what may leave the PC. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `DATA`. What is personal data is `docs/brief.md` "Personal Data". The threats these answer are T3, T15 to T19, from `[Voice]` T24, T26 to T28, T36, T37, T39 and T74, from `[Overlay]` T64 to T66 and T70, and from `[Public]` T32, in `docs/security/threats-by-boundary.md`.

## Where It Is Kept

The folders that Windows and OneDrive sync or back up by default are the roaming profile, Documents and the Desktop. The local application data is none of them, and belongs to the player's account alone (T15, T19).

> **DATA-1** `[Ledger]` The app MUST keep its files (the ledger, its log and its settings) under the player's local application data (`Environment.SpecialFolder.LocalApplicationData`), never under the roaming application data, Documents, the Desktop or a folder OneDrive manages.

> **DATA-2** `[Ledger]` The app MUST NOT give any account access to its folder or its files beyond what Windows gives a new folder under the local application data.

## What Is Kept

The ledger keeps the record of play, and not who played, so that a leak of it says as little as it can about the player (T17).

> **DATA-3** `[Ledger]` The recorder MUST keep, of the telemetry and `Game.log`, only the fields the ledger's design (`docs/ledger.md`) names, each for a feature that uses it.

> **DATA-4** `[Ledger]` The recorder MUST NOT keep the player's handle, their account or character IDs, a server's or shard's address, or another player's name.

## The App's Log

The log holds what happened, by kind, count and duration, and no values, so that it can be shared to ask for help (T16).

> **DATA-5** `[Ledger]` The app's log MUST NOT hold a value from the telemetry, `Game.log` or the ledger: no amount, balance, name, ID, address or location, and no frame or line, whole or in part.

> **DATA-6** `[Ledger]` An exception that may carry input MUST be logged by its type and the method that raised it, never by its message, its data or a stack trace with file paths.

> **DATA-7** `[Ledger]` A test MUST feed made-up telemetry and `Game.log` lines carrying marker values through the parsers and the recorder, and fail if any marker appears in the log.

## The Ledger's Integrity

The raw events are the ledger's truth, and every report is derived from them (`docs/brief.md` "The Ledger"), so they survive a crash and are never changed (T3, T18).

> **DATA-8** `[Ledger]` The recorder MUST write an entry through to the disk before it treats the entry as recorded.

> **DATA-9** `[Ledger]` Loading the ledger MUST set aside a torn or unreadable record, keep every other record, and log how many it set aside.

> **DATA-10** `[Ledger]` A raw event MUST NOT be changed or removed once written; a label or a correction is a later record.

> **DATA-11** `[Ledger]` At most one instance of the app MUST write the ledger at a time.

> **DATA-12** `[Ledger]` Each raw event MUST name the game version it came from.

## The Player's Voice and Words

From `[Voice]`, the app hears the player while push-to-talk is held, and turns what they say into text. Both are the player's, and are kept no longer than the exchange they are for (T28, T36, T37, T39).

> **DATA-14** `[Voice]` The app MUST open the microphone only while the push-to-talk button is held, MUST close it at the button's release or after 15 seconds, whichever comes first, and MUST send no audio captured at any other time (T28). A command takes a few seconds to say, and the limit keeps a stuck button or a missed release from leaving the microphone open.

> **DATA-18** `[Voice]` The player's voice MUST be held only in memory, never written to a file, a temporary one included, and MUST be released once its text is recognised or its exchange ends (T36).

> **DATA-19** `[Voice]` What the player said, the requests sent to a cloud service and the answers they return MUST NOT be kept beyond their exchange: not in the ledger, the app's log or a file. The log names what happened (an utterance recognised, a phrase matched, an action sent, a limit reached), never what was said or answered (T37). The one exception is the speaking voice's list of words spelled out (`spelled-words.txt`, `docs/voice-speaking.md` "The Speaking Voice"), which MAY keep each word the voice spelled out, alone, lower-cased and with its count, and nothing else: no sentence, time or order of speaking. A lone word with a count says little of what was asked or answered, and the list is what shows which words the game's lexicon lacks. The crew member's notebook is another exception, under DATA-24, Mags's notes on the player another, under DATA-32, the developer's transcript another, under DATA-30, and a follow-up's context the last, under DATA-31. From `[Overlay]`, what the player said, what they typed and what they were answered MAY be held beyond their exchange in the memory of the background app and the UI process alone, for the overlay's history, and MUST NOT be written to a file or a log by either (`docs/overlay.md` "The History").

The developer needs to see what Mags heard, what it queried, what came back and what it said, since the log holds none of it and so can't show why an answer failed (`docs/app-files.md` "The Transcript"). A transcript is the player's words and their data in one file, so it is the developer's tooling only, compiled into a build they publish for themselves and never into a release (T37).

> **DATA-30** `[Voice]` Only a build published with the transcript (`scripts/publish.ps1 -Transcript`, which defines the constant `TRANSCRIPT` and stamps `.transcript` on the informational version) MAY append each exchange, spoken or typed, to `transcript.jsonl` in the app's folder (DATA-1, DATA-2): the words as recognised or typed, each request's messages as sent, each tool call and its result or refusal as sent back, the answer as spoken, the times and how the exchange ended. A build without the constant MUST NOT write it, nor offer a setting that would. Its lines MUST NOT reach the app's log, and DATA-20's test MUST run with the transcript written too, and fail if a marker reaches the log (T37). A release MUST NOT be packed from a build with it (DEV-18).

A follow-up ("and last week?") means nothing without the question before it, and asking the whole question again costs the player more than a few words in a fight (`docs/crew-member-speech.md` "Memory"). A crew mate asks back ("which ship?") and uses the answer, which means nothing without his question (`docs/crew-member-character.md` "What Makes a Crew Mate"). So the player's own words are carried, and Mags's last answer when its exchange ran no query. A result is never carried, nor an answer of an exchange that ran a query, since either may hold text from the game, and an exchange that text has entered carries out no action (GAME-16): a command spoken just after a question would be refused (#714).

> **DATA-31** `[Voice]` The background app MAY hold, in memory alone, the player's words of the last two exchanges that ended in an answer, and the answer as spoken of the last of them when that exchange called no query, or in its place a remark Mags made since at a moment, whose exchange offered no tool (`docs/voice-callouts.md` "Mags's Moments"), cut to its last 1,000 characters, and send them before the next question's words, so that a follow-up, or the player's answer to a question Mags asked or a remark he made, is understood. It MUST NOT carry a query's result, a tool's input, or an answer of an exchange that called a query or a tool of no known name, from one exchange to the next; an answer of a later exchange that ended in one MUST replace the answer held, or drop it where it may not be carried. It MUST drop the words and the answer five minutes after the last exchange ended and at the shutdown, and MUST NOT write them to a file or a log (T37). A test MUST feed exchanges whose results, and answers of exchanges that called a query, carry marker values, and fail if a marker reaches the next exchange's requests; and one whose answer, of an exchange that called no query, carries a marker, and a remark that carries one, and fail if either reaches the log, or a request after five quiet minutes or the shutdown.

The crew member keeps what the player tells it, and what they want, so that it can build on it in a later exchange (`docs/crew-member-store.md` "What Is Kept"). It keeps the values the player asked it to keep, never their words.

> **DATA-24** `[Crew]` The crew member's notebook (`notebook.jsonl`) MAY keep a typed action's values that the player asked for (keys, enums, numbers and the store's names turned into keys), with the time each record was written and the game's build, and the goals' watch's records of a goal met and a reminder spoken. It MUST NOT keep the player's words, the LLM's text, the time of an exchange beyond its record's own, or anything of the game's state the player did not give as the action's value. It is kept as the ledger is: in the app's folder (DATA-1, DATA-2), written through before it counts (DATA-8), a torn record set aside (DATA-9), and a correction a later record (DATA-10). It MUST leave the PC only through the views the LLM's queries read, never whole (T37).

A crew mate is mostly shared history, so Mags keeps a short notebook of his own of what he has learnt of the player (`docs/crew-member-character.md` "What Makes a Crew Mate", `docs/crew-member-store.md` "Mags's Notes"). It is the LLM's text, kept beyond its exchange and sent in every later one, so it is bounded as text from the game would be, written only where no such text could have steered it, and the player can read and erase it (T37, T74).

> **DATA-32** `[Voice]` Mags's notes (`notes.json`) MAY keep, in the app's folder (DATA-1, DATA-2), at most ten notes that `keep_note` wrote, each at most 200 characters once cleaned of GAME-13's characters and holding no digit, and nothing else: no time, and nothing of the exchange that wrote it. A note MUST be kept only from a spoken exchange that has called no query nor a tool of no known name, never beside an action, at most one an exchange, and MUST NOT be the player's words, their handle or another player's name; `keep_note`'s description asks the model for each, since the app knows neither name. A change MUST rewrite the file whole, so that an erased note is gone from it. The notes MUST be sent only in the briefing of an exchange's first message, each re-checked against these bounds as it is read, and MUST NOT reach the app's log. The player MUST be able to list them and erase any or all of them (the settings window's Mags's Notes page, `docs/overlay.md` "Mags's Notes"; `mags notes`, `docs/app-commands.md`). A test MUST keep a note carrying a marker and fail if the marker reaches the log or a tool's result, and MUST fail if a note is kept from an exchange that called a query (T37, T74).

> **DATA-20** `[Voice]` A test MUST feed made-up utterances and answers carrying marker values through the speech, LLM and action paths, and fail if any marker appears in the log (T37).

> **DATA-21** `[Voice]` The push-to-talk reader MUST keep only whether the chosen button is held, MUST NOT keep, log or pass on any other key or button, except the one pressed while the player picks the button, and MUST NOT install a low-level keyboard or mouse hook (T39). Raw Input and the HID API read a device without one, and a low-level hook is what keyloggers use and what security tools flag.

## The Overlay's History

From `[Overlay]`, the overlay shows what the player said and typed and what they were answered, as it happens and as a history to scroll back through (`docs/overlay.md` "The Conversation Panel and Typed Questions"). The background app holds the history for the whole run, so that it lasts while the UI comes and goes with the game, and sends it over the pipe. So the player's words are held for hours rather than an exchange, in two processes, and cross the pipe both ways, which DATA-19 allows in memory alone (T70).

> **DATA-28** `[Overlay]` The overlay's history MUST hold at most 200 lines, and no more than fits a `conversation` message of 56 KiB as written, the oldest dropped first, each line cut at 2,000 characters, and MUST be gone when the background app exits, so that however long the run it holds only the last of what was said (T70).

> **DATA-29** `[Overlay]` A test MUST feed made-up utterances, typed questions and answers carrying marker values through the history, the pipe's messages that carry them in both directions and the panels that show them, and fail if any marker appears in the app's log or a file either process writes (T70).

## Reading the Keyboard for the Settings Window

From `[Overlay]`, the settings window picks a push-to-talk button and the overlay's hotkey (ADR 0052). The background app picks the button, through Raw Input, which reads every device whatever window is in front, on a message any client of the pipe could send; and it registers the hotkey and reads its press through the same Raw Input reader, since the game blocks registered hotkeys while it has the focus, and that reader sees every key the player types (T65, T66).

> **DATA-26** `[Overlay]` A pick of a push-to-talk button started over the pipe MUST start only while a window of the connected client's process is the foreground window, MUST take a press only while one still is, dropping any other unkept, and MUST end at the first press it takes, at the client's going or after 10 seconds. The picked button's name MUST be sent only to the client that asked, and MUST NOT be logged (T66). So a pick never reads a key typed in another window, and can't be started during play.

> **DATA-27** `[Overlay]` The background app MUST read the overlay's hotkey only through `RegisterHotKey` and the process's one Raw Input reader, with no low-level hook, and MUST read the keyboard for it only while the hotkey is registered. Of the keys Raw Input gives, it MUST keep only whether the combination's key is down and whether each of Ctrl, Alt, Shift and Win is held, MUST drop every other key at once without keeping, logging or passing it on, and MUST clear the bytes Raw Input gave once read. The settings window MUST pick the combination from its own window's key events alone, while it holds the focus, and MUST keep nothing of them but the combination picked (T65).

## What Leaves the PC

Nothing leaves the PC in `[Ledger]`. From `[Voice]`, what is sent to a cloud service is a decision written in the code, not a default (T26). Where the requests go and how they are bounded is `docs/security/cloud-services.md`.

> **DATA-13** `[Voice]` What goes to a cloud service MUST be only the player's words, or their audio, for the utterance they spoke, their words of the two exchanges before it and the last answer under DATA-31, and the fields an allow-list names in one place in the code. The list MUST NOT name the player's handle, their account or character IDs, a server's or shard's address, or another player's name (T26). `docs/voice-llm-allow-list.md` "The Allow-List" names its fields.

The character's vitals are health data: worked out by the game, not measured from the player, but a health and a heart rate that follow the player's play say something about it. A `query` over the view `player_now` sends them (`docs/voice-llm-readings.md` "The Game's Readings as Views"), and only as an answer needs them. The state note sends a vital out of its normal band in the first message of every exchange, unasked, so that an answer can take it into account, and so it sends the band alone, with no figure: "health low", "heart rate high", "body temperature cold" (`docs/voice-llm-briefing.md` "The State Note").

> **DATA-23** `[Voice]` The character's vitals (health, oxygen, food, drink, body temperature and heart rate), and the last wound `Game.log` showed (`bleeding` or `downed`, with the minutes since it), MUST leave the PC only in a result of `query` over the view of the character's state (`docs/voice-llm-views.md` "The Store's Query"), in the exchange whose query read it, each as its figure rounded as `docs/voice-llm-allow-list.md` "The Allow-List" gives it and its band, or the wound as its word, or the vitals in the state note of an exchange's first message, each as its band alone and only when out of its normal band; never as the game sends them (a `Gauge`'s `current` and `max`, or an unrounded value) (T26).

For `query`, the allow-list is the store's views (`QueryViews`, `docs/crew-member-query.md` "The Views"): a query can read only them, and only the tables' columns they read (`docs/crew-member-query.md` "The Query"), so that no query reaches a value they don't hold. Their test fills the store's own tables, as `StoreTables` defines them, with a marker in every column no view reads, and generates its hostile queries from the tables and views, so that a table or view added later is tested with them (`docs/voice-llm-allow-list.md` "The Allow-List").

> **DATA-17** `[Voice]` A test MUST build every kind of cloud request from made-up input carrying marker values in every field the allow-list does not name, and fail if any marker appears in a request (T26). For `query`, whose allow-list is the store's views (`docs/crew-member-query.md` "The Views"), a test MUST fill every table of the store with marker values in every column no view holds, read every view whole, and run a set of hostile queries: a table named, `sqlite_schema`, each of the build's eponymous virtual tables by name and as a table-valued function, a common table expression named as a view, `count(*)` of a table no view reads, a compound select, `PRAGMA`, `ATTACH` and a write; and fail if a marker reaches a result or a hostile query runs (`docs/crew-member-query.md` "The Query").

> **DATA-16** `[Public]` The app MUST send nothing about its player to anyone but the services the player set up: no crash reports, analytics or update checks that carry their data (T32).

## The Keys

From `[Voice]`, each cloud service is called with a key the player holds, which spends their money (T24, T27).

> **DATA-15** `[Voice]` An API key MUST be kept by Windows' Credential Manager, as a generic credential persisted on this PC alone (`CRED_PERSIST_LOCAL_MACHINE`, so that a roaming profile does not carry it), read only when a request needs it, and never written to a file, the settings, the log, an exception's message or the repo (T24, T27).

> **DATA-22** `[Voice]` The command that sets a key MUST read it from the console without echoing it, never from a command-line argument, an environment variable or a file, so that no key is kept in the shell's history, which PowerShell keeps under the roaming profile (T24, T27). From `[Overlay]`, the settings window MAY set a key too, from a masked field, and MUST hand it straight to Credential Manager, never over the UI's channel (ADR 0043).

From `[Overlay]`, the UI process holds a key from the moment the player types it until Credential Manager keeps it (ADR 0052, T64). Each setting but the key crosses the pipe, so the key is the one a mistake would most easily send along with them.

> **DATA-25** `[Overlay]` The settings window's key field MUST be masked, with copying, cutting, undo and dragging its text out turned off, and MUST be cleared once the key is kept or refused, or the page is left. The UI MUST keep the key only through the code that keeps it under DATA-15, in a project of `src/Shared/` that both executables reference, and MUST NOT send the key or any part of it over the pipe, read a key back from Credential Manager, or write it to a file, a log or an exception's message. It MUST tell the background app only that a key changed, by the key's name, so that whether a key is set is the background app's to say (T64).
