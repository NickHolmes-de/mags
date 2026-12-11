# The Overlay

The overlay: its switch, its two modes, its panels and what each shows, typed questions and the readings (`docs/brief.md` "The Overlay"). It says what the overlay does and why; the documents of its code say how (`docs/app-ui.md` "The Overlay's Windows", `docs/app-hotkey.md`, `docs/app-pipe.md` "The Overlay", `docs/app-files.md`, `docs/voice.md`), and each section names the types that do its part. The report window, a normal window of the same process, is `docs/report-window.md`.

Decided elsewhere, and not repeated here:

- **ADR 0043**: the overlay is a window of the UI process, which only the background app starts, and which shows what the app sends over the pipe and does nothing substantive itself.
- **`docs/app-measuring.md` "The UI Executable"**: the UI's targets beside the game: memory that does not grow once the overlay has settled, under 0.5 % of one core while nothing it shows changes, and a working set of at most 150 MB.
- **`docs/voice.md` "The Silent Mode"**: the one part of voice the player can switch off.
- **The scope's questions**: #165, a silent mode; #614, the derived readings and the report window stay in this milestone; #615, the interactive mode is a toggle, for now.
- **The requirements**, from the threats the overlay was scored against (`docs/security/threats-by-boundary.md` "B10"): GAME-14 (the overlay's windows and the game's process), GAME-23 (the watch of the front window), GAME-24 (the interactive mode), GAME-22 (text cleaned before it is shown), GAME-19 and DATA-27 (the hotkey), LOCAL-11 (the pipe takes no action to the game), LOCAL-14 (the UI's start), LOCAL-16 (the messages checked), LOCAL-17 (typed questions), DATA-19 (nothing said is written), and DATA-28 and DATA-29 (the history's bound and its test).

The examples here are made up.

## The Switch

One setting switches the whole overlay, so that a player who doesn't want it pays nothing for it.

- **The setting** is `overlay` in `settings.json`, off by default and not written then (`docs/app-files.md` "The Settings"), so that nothing is drawn over the game until the player asks for it, as the hotkey is none by default (GAME-19).
- **Where the player sets it**: the tray's "Overlay" item, with a check mark, and a switch on the settings window's General page, kept in step through the background app (`docs/app-pipe.md` "The Settings"). One switch needs no page of its own; the panels are placed in the overlay itself ("Placing a Panel").
- **Off, it costs nothing**: the UI process doesn't run for the overlay, and the overlay's hotkey is not registered (`docs/app-hotkey.md`). The UI still runs while the settings window or the report window is open, since those are its own windows (ADR 0043).
- **On, the UI follows the game.** The background app starts the UI with `--overlay` as `GameDetection` finds the game, and tells it the game's process (`docs/app-pipe.md` "The Overlay"). As the game stops, the UI hides the overlay and ends, unless one of its windows is open (`OverlayFollower`). Switched on while the game runs, the overlay starts at once; switched off, it hides at once. So nothing of it runs between games. A UI that goes while the game runs with the switch on is started again, once until the game or the switch changes, so that one ending as the game started again follows the new run.
- **Setting Up's step** for the Overlay Hotkey says what the app is without it: "no interactive mode" (`docs/app-ui.md` "The Settings Window").

## Being in Front

The overlay shows only while the game, or the overlay itself, is in front, so that it never draws over another window the player switched to, such as a browser on the same monitor. Its code: `ForegroundWatch`.

- **How the UI learns it**: `SetWinEventHook` for `EVENT_SYSTEM_FOREGROUND` with `WINEVENT_OUTOFCONTEXT` (GAME-23), which loads nothing into any process, for every process, since one for the game's alone would not say when it leaves, and only while the overlay follows a game. At each event, and once with `GetForegroundWindow` as the hook is set, the UI compares the foreground window with its own windows by handle, and its process (`GetWindowThreadProcessId`) with the game's. It reads nothing else of the window, its title and program included, logs nothing of it, and opens no handle to the game's process (GAME-14).
- **The game's window** is the foreground window whose process is the game's. Its monitor (`MonitorFromWindow`) is the one the panels are placed on, read again each time the game comes to the front, and its working area (`GetMonitorInfo`) read again as the displays change (Avalonia's `Screens.Changed`).
- **A hook that can't be set hides the overlay**, since the UI then can't hide it as another window comes to the front (GAME-14). The UI tries again at each redraw, a press of the hotkey included, and every 5 seconds. A press meanwhile opens nothing, and its `hotkeyOutcome` says `frontNotWatched`.
- **Shown** while the foreground window is the game's or one of the overlay's own; **hidden** at once otherwise. A panel fading as the game left goes on fading while hidden, so that it is not shown again stale.
- **Borderless windowed only** (ADR 0043): over an exclusive-fullscreen game nothing shows, which the UI can't detect and doesn't try to.

## The Modes

Two modes: always on, whose panels only show, and interactive, whose panels the player can use. What bounds them:

- **The interactive mode is the one exception to GAME-14's click-through and focus** (GAME-24). The overlay takes the focus only on the player's press of the hotkey, never on its own, and gives it back as the hotkey closes the mode; no other state takes input. So the game loses its input as on Alt+Tab.
- **With the game's window, the overlay learns whether it is in front and on which monitor** (GAME-23, "Being in Front"), **and makes it the foreground window again** as the hotkey closes the mode. Both are calls to Windows' window manager: nothing is drawn into the game's window, its frames or its process, and nothing is sent to it (GAME-1, GAME-2).
- **A typed question carries no action** ("Typed Questions"), so that the pipe still takes none to the game (LOCAL-11).
- **The mode's key is the overlay's hotkey**, so that the app reads no other key (DATA-27). A mode shown only while a key is held would need the key's release, and so a new reading of DATA-27; it is a toggle (#615).
- **What the overlay shows of an exchange is held in memory only** ("The History").
- **The same window takes input**, not a normal window, which would take the focus just as the mode does, adding no safety, and cover the game away from the panels.

`OverlayFollower` owns the mode, and `PanelWindow` and `BackdropWindow` draw it.

### Always On

- **Every panel's window lets every click through and never takes the focus** (GAME-14, `docs/app-ui.md` "The Overlay's Windows").
- **It shows the panels the player chose** that hold something now ("The Panels"). A panel with nothing to show draws nothing, so that the overlay at rest is empty over the game.

### Interactive

- **Opened and closed by the overlay's hotkey**, a toggle (#615). The background app owns the hotkey and sends each press (`docs/app-hotkey.md`); the UI owns the mode, since only it knows whether the game is in front.
- **A press opens it only while the overlay is shown**, so while the game is in front; otherwise it does nothing (GAME-24).
- **Taking the focus**: Windows lets a process bring its window to the front only with the right, which a press gives the background app, and which it passes only to a UI process it started and that still runs (GAME-24, `docs/app-pipe.md` "The Overlay"). The UI keeps the foreground window, the game's, takes the click-through and no-activate styles off its panels, and activates the conversation panel with its field focused, so that the player can type at once (`PanelWindow.TakeTheFocus`).
- **A mode that can't take the front closes at once**, as for a UI that outlived an earlier run of the background app and so was passed no right, or with no screen known for the backdrop, so that a backdrop never takes the clicks while the game keeps the keyboard.
- **Each press is logged at the step where it stopped**, with no detail of the game or the PC (DATA-5), so that a press that opened nothing in play says why. The UI keeps no log, so it answers each press with a `hotkeyOutcome` from a fixed set, which the app logs.
- **The backdrop**: a window over the whole of the game's monitor, dimmed a little, under the panels. It takes every click not on a panel, so that a click beside one never reaches the game, which would take the focus back with the mode open. It never takes the focus itself (`WS_EX_NOACTIVATE`). At its top it names the hotkey that closes the mode ("Alt+O closes"), so that the player always sees the way back.
- **What it shows**: every panel, framed with its title, whether or not it has something to show. Each panel that shows in the always-on mode has a switch, "Always on", for whether it shows there; one switched off is drawn at 40 % opacity (`PanelWindow.DimmedOpacity`), so that it can be switched on again. Each can be dragged ("Placing a Panel").
- **Closing by the hotkey**: the UI hides the backdrop, puts the always-on styles back, and makes the window it kept the foreground window again (`SetForegroundWindow`), if it still exists (GAME-24).
- **Closing because another window took the front**, as on Alt+Tab or the Windows key: the focus is left where the player put it, so that the overlay never pulls the game forward over a window they chose, and the overlay hides ("Being in Front"). Once one of the overlay's windows has had the front, the game's own window counts as another, so that Alt+Tab back to the game closes the mode too.
- **Closing as the game stops**, and **as the link to the background app ends**, since the overlay shows only while it is connected (GAME-24).
- **No other key closes it.** Escape is the game's menu key, and pressed out of habit it would close a mode the player meant to keep.

## The Panels

A panel is a block of the overlay with one job, drawn in a window of its own. Each panel kind is a case of a closed hierarchy (`OverlayPanel`), so that a new one fails the build until it has its view, its modes and its default place.

- **A window per panel**, not one over the monitor holding them all, so that a change redraws only that panel's small surface, and a panel's place is its window's place (`PanelWindow`). A window costs about 0.5 MB of working set, far inside the UI's 150 MB.
- **What a panel holds**: its kind, the modes it shows in, whether the player chose it for the always-on mode, and its place.
- **Which mode shows each**:

| Panel | Always on | Interactive | Shows in the always-on mode while |
|---|---|---|---|
| Voice | yes | yes | something was heard or said, until it fades ("The Voice Panel") |
| Hydrogen | yes | yes | there is a reading ("The Readings") |
| Trip fuel | yes | yes | there is a reading |
| Earnings | yes | yes | there is a figure |
| Status | only while the ledger can't be written | yes | the ledger can't be written ("The Status Panel") |
| Conversation | no | yes | never |

- **Chosen by the player**: each always-on panel can be switched off for that mode from its frame in the interactive mode. All are chosen by default, since each shows only while it has something to say.
- **The notebook's and goals' panels** come in their own milestone, as panels of this system.
- **The text a panel shows from the game or the LLM is cleaned** (GAME-22): GAME-13's characters are replaced through one function both executables reach (`UnsafeCharacters.Replace` in `Mags.Protocol`), since the UI references nothing of the backend's.
- **The look**: a dark, translucent background and Mags Dark's text colours, with no frame in the always-on mode, so that a panel reads as a note over the game and not as a window.
- **At rest a panel draws nothing**: no timer or animation runs while what it shows doesn't change, so that the UI's CPU target holds. The voice panel's sign and a fade run only while they are needed.

### Placing a Panel

- **A place is held relative to the game's monitor**, so that it survives a change of resolution or of monitor: the corner nearest the panel (`topLeft`, `topRight`, `bottomLeft`, `bottomRight`), and its distance from that corner as a share of the monitor's width and height.
- **A panel is never off the monitor**: it is moved in until it lies wholly on the game's monitor, and one larger than the monitor is at its top-left corner (`PanelPlace`).
- **Moved by dragging** in the interactive mode, by a left press anywhere but its switch, and on the conversation panel anywhere but its own view. A press that moves it less than 4 pixels each way is a click and sends nothing, so that the panel keeps following its default place. A drag that ends without a release, as when the capture is lost or the mode closes, puts the panel back. As the drag ends, the UI works out the nearest corner to the window's centre and the shares, each from 0 to 1 (`PanelPlace.Of`), and sends a `setPanel` with the panel's switch as last flipped; the app checks it (LOCAL-16), writes it and sends back the panels as it holds them. A panel shows where the app says, never where it was dropped, so that a write that failed puts it back. A flip of the switch sends the place last dropped at, so that a drop and a flip before the app answers keep both.
- **The settings** hold `overlayPanels`, one entry for each panel the player moved or switched off (`docs/app-files.md` "The Settings"). A panel with no entry is at its default place and chosen, so that a later build can move a default.
- **The default places**, to be tried in play: the voice panel on the left, halfway down, below the status panel with room for its every line at up to 150 % scaling; the readings in a column at the top right, hydrogen, then trip fuel, then earnings; the status panel at the top left, 24 pixels in on a 1920 by 1080 working area; the conversation panel in the middle.

## The Voice Panel

What the player said and what the app answered, as it happens, so that the player sees what was heard and never wonders whether the app works. In the silent mode it shows everything voice would say (`docs/voice.md` "The Silent Mode"). Its code: `VoicePanel` over `VoicePanelModel`, from the stages the app sends (`docs/app-pipe.md` "The Overlay").

- **The stages it shows**:
  - **Listening**, while a push-to-talk button is held, with "chat muted" in private mode once the mute key went down, "chat not muted" if it was refused, or "chat open" in shared mode, so that the player sees whether their chat hears them (`docs/voice-listening.md` "The Two Modes").
  - **Heard**: the text recognised, in quotation marks and a muted italic, so that what the player said reads apart from what answered it.
  - **A command**: each command sent, by its phrase, with the tone's mark ("✓ Deploy landing gear"); one not sent shows its clip's words.
  - **Waiting for the answer**: a sign from the hand-over to the LLM until the first sentence or the exchange's end, so that a wait of seconds is never silent. It is three dots that step every 0.4 seconds (`VoicePanelModel.SignStep`), not an animation, which would redraw every frame.
  - **What is spoken**: each sentence of an answer or a debrief as the speaker starts it, so that the text keeps in step with the speech, and each clip's and callout's words as it plays (`docs/voice-callouts.md`). A sentence dropped because its exchange ended is never shown.
- **What it holds**: the last utterance and what answered it, then the callout or debrief that followed, at most the last 6 lines (`VoicePanelModel.MostLines`), so that it stays small over the game. A new press clears it.
- **It appears** when a stage comes with something to show, and **fades** 6 seconds after the last line finished speaking, or in the silent mode after its reading time, so that a line stays as long either way; not while a button is held, the sign shows, or a sentence is spoken. The fade takes half a second; once faded its window is hidden, so that it draws nothing at rest. The timings are tried in play and changed here.
- **In the interactive mode** it shows whole, without fading, so that it can be placed.
- **Nothing is written** (DATA-19): the stages are held in memory only, and neither process logs them (DATA-5, DATA-20).

## The Conversation Panel and Typed Questions

A lasting record of what was said, to scroll back through, and a field to type a question, in the interactive mode only. Its code: `ConversationHistory` and the typed question's path in the background app (`docs/app-pipe.md` "The Overlay"), and `ConversationPanel` over `ConversationPanelModel` in the UI.

### The Panel

- **The history above, the field below**, 480 pixels wide. The history scrolls, at most 360 pixels high, and keeps to its end, so that the newest line is in view.
- **Each line** has its time of day (`20:05`). What the player said or typed is in quotation marks and a muted italic, and a command has the tone's mark, as on the voice panel. Each line is cleaned as it is shown (GAME-22).
- **It holds the history the app sent** as the mode opened, then each line added after, skipping one it holds by its `id`, since a line can come just before the history that holds it. It empties as the link goes.
- **The field** takes the focus as the mode opens and holds at most 500 characters, cut short of a pair of surrogates the bound would split. Enter sends the question trimmed and clears the field; an empty one sends nothing. One that can't be sent is put back unless the player has typed since, so that it is never lost unseen.
- **A muted line under the field** says, in the UI's words, that the LLM keeps nothing between exchanges (DATA-19, `docs/voice-llm.md` "When It Is Called"): "Each question stands alone. Mags doesn't remember earlier ones." The panel looks like a chat, and without the line a player would type "and last month?" and get a wrong answer.

### The History

- **Held in the background app**, in memory only, so that it lasts while the UI comes and goes with the game, and is gone when the app exits. Neither process writes it (DATA-19), since kept it would be personal data that outlives a version. It is held whether or not the overlay is on, and sent only to a UI connected with it on.
- **What it holds**: every line the voice panel shows but the passing stages, listening and waiting, each with its kind and its local time of day, so that a line missed while looking away is there to read back.
- **Its bound** (DATA-28): at most 200 lines, and the oldest dropped until the whole history, as the `conversation` message it is sent as, is at most 56 KiB, so that its memory stays flat however long the app runs, and it fits one message under the pipe's 64 KiB bound however its text is escaped (`docs/app-pipe.md` "The Messages"). A line longer than 2,000 characters is cut there.
- **Sent to the UI** whole as the panel opens, and line by line after.

### Typed Questions

- **Checked by the app** (LOCAL-17): at most 500 characters, and not empty or sent while the overlay is off, each refused with a line in the log that says why and holds no word of it. One taken is a `typed` line of the history.
- **An exchange without actions** (LOCAL-17): the LLM is offered `query` and `ship_build` but not `game_action` nor `keep_note`, and the text is matched against no fixed phrase, the confirmations included, so that the pipe takes no command that acts in the game (LOCAL-11). A player at the keyboard has the game's own keys, so a typed action would fail the test for a feature (`docs/brief.md` "The Test for a Feature"). It goes to the service with the allow-list's fields alone (`docs/voice-llm-allow-list.md` "The Allow-List").
- **It counts against the hourly bound** of 60 exchanges (CLOUD-7, `docs/voice-llm-checking.md` "The Limits"), so that typing can't spend more than speaking.
- **It ends as a spoken exchange ends** (`docs/voice-llm.md` "One Exchange"). Closing the interactive mode doesn't end it: its answer still lands in the history.
- **The answer goes to the speaker, as a spoken question's does**: spoken, or in the silent mode shown, each sentence an `answer` line of the history as it starts, queued with the callouts and debriefs. The voice panel shows `waiting` meanwhile. Without a key, or past the hourly bound, the speaker says the clip, and its words are a line of the history.
- **Typed text is never logged**: the log names a typed exchange as it names a spoken one, by its ending and counts alone (`docs/voice.md` "The App's Log").

## The Status Panel

What the settings window's Status page shows, so that the player sees the app's state without leaving the game. Its code: `StatusPanel` over `StatusPanelModel`.

- **Its lines**, in the interactive mode, from the messages the Status page reads, in the page's words (`StatusWords`), so that the two never say it apart: the app's state first ("Recording · LIVE"), then the game and its build, telemetry, what the build offers, voice with its notes, and the ledger (`docs/app-ui.md` "The Settings Window"). The game's channel and build are cleaned (GAME-22). The link is not a line, since the overlay shows only while it is connected; nor are the steps left, which the settings window does.
- **No actions**: "Switch on", "Try voice again" and the steps stay on the settings window and the tray, so that an action never starts from a window over the game (ADR 0052).
- **In the always-on mode only while the ledger can't be written**, with its first line alone, so that the one problem that costs the player their record is seen over the game (`StatusPanelModel.LedgerProblem`).

## The Readings

The derived readings (`docs/brief.md` "Derived Readings") as panels. Each passes the test for a feature (`docs/brief.md` "The Test for a Feature") or is not shown. Each is worked out in the background app, where its sources are, and sent only when its shown value changes, so that the UI only draws (ADR 0043); only while a UI is connected with the overlay on; and as a UI connects, with its value now, none included, since the UI starts afresh with each game (`docs/app-pipe.md` "The Overlay"). Their panels are `HydrogenPanel`, `TripFuelPanel` and `EarningsPanel` over their models. In the interactive mode each shows whole, and says so when it has no reading.

### Which Pass the Test

| Reading | The test | Shown |
|---|---|---|
| Minutes of hydrogen left at this burn | Passes: the HUD shows the tank's share, not how long it lasts at this burn | Yes, the hydrogen panel |
| The fuel the next leg usually takes, against the tank | Passes: the game shows no trip's usual fuel | Yes, the trip fuel panel |
| This session's aUEC per hour | Passes: the game shows the balance, never a rate | Yes, the earnings panel |
| The current run's costs so far | Passes: the game shows no run | Yes, the earnings panel |
| The last run's result | Passes: the game shows no run's profit | Yes, the earnings panel |
| Seconds of boost left | Fails: the HUD's boost bar shows the reserve where the eyes are, and a boost lasts a few seconds | No |

### Hydrogen

- **The reading** is the one the callout speaks (`HydrogenEndurance`, `docs/voice-callouts.md` "Hydrogen at This Burn"), in whole minutes ("Hydrogen: 23 min at this burn"), and below 2 minutes "under 2 min".
- **Shown only while** it has a reading, as the callout speaks only then: seated as `PILOT`, not landed, with a fall measured.
- **Sent** when its whole minutes change, at most once every 5 seconds, since each send redraws the panel; and at once as it turns known or unknown, so that a reading is never shown after it is gone.

### Trip Fuel

- **The reading** is the one the trip's callout checks (`TripFuelCheck`, `docs/voice-callouts.md` "Fuel for the Trip"): for each fuel with a reading, the usual share of the tank the leg takes and what is left after it, and the same for the leg that used the most, a line each (`TripFuelPanelModel.Line`): "Trip hydrogen: usually 18 % of the tank, 41 % left after (most 26 %, 33 % left)".
- **A word where the callout would speak**: "Not enough" or "Tight" above the line in `Danger`'s colour, so that the warning reads at a glance. A share left below 0 reads "runs dry".
- **Shown while** the callout's conditions hold, until the target is cleared at the arrival or set again, or the player leaves the pilot's seat or the ship. A target set again ends it even for the same destination, since the player may have moved. The jump's start is not logged (`docs/game-log-travel.md` "Quantum Travel"), so the reading lasts through the jump.
- **Sent** as the check is worked out, and with none when it ends. A check that comes once its target is gone is dropped.

### Earnings

One panel of up to three lines, each shown only when it has a figure. Its code: `EarningsWatch` and `LedgerEarnings` (`docs/ledger-measures.md` "This Session's Earnings").

- **This session's aUEC per hour**: the session's entries but the spending kept apart (`docs/ledger-runs.md` "Kept Apart"), over its time in the universe less the gaps while the app was not watching. Shown from 15 minutes in, so that one early sale doesn't show as a wild rate, and rounded to 100 aUEC an hour. "This session: 61,300 aUEC an hour."
- **The current run's costs so far**: the open run's activity, costs and age, as the report shows an open run (`docs/ledger-runs.md` "How a Run Is Made"), for a run with an entry in this session, the one started last. "Trading: 12,400 aUEC spent, 25 min", and past an hour "2 h 15 min".
- **The last run's result**: the activity and profit of the last run closed in this session. "Last run, mining: 48,200 aUEC profit."
- **A figure below 0** is a positive figure with its word, "loss" or "down", as the views give it (`docs/crew-member-query.md` "The Views"), so that a sign is never missed. The pipe carries the signed figure, and the UI words it (`EarningsPanelModel.LinesOf`).
- **Computed** off the dispatcher at each change of the balance and once a minute, since the rate and the run's age move with time alone, and only while a UI is connected with the overlay on and the game runs, so that the ledger is read for nobody otherwise.

## Mags's Notes

The player sees and erases Mags's notes on them (`docs/crew-member-store.md` "Mags's Notes", `docs/crew-member-character.md` "The Choices Made", what his notebook keeps) on a page of the settings window, Mags's Notes, after Phrases, not in the report window nor a panel over the game. Its code: `NotesPage` over `NotesModel` in the UI, and `NotesAsks` in the background app; what it adds to the pipe is `docs/app-pipe.md` "Mags's Notes".

- **Why the settings window**: the notes are what the app keeps about the player and sends in every exchange, a privacy control as the Anthropic key is, and read away from play. The report window holds the ledger's figures and what labels them; erasing a note there would put what Mags keeps beside what the game recorded, which the notes' file keeps apart from the ledger. A panel over the game would put erasing in reach of a stray click during play.
- **What it shows**: each note after its letter, as the briefing names it, cleaned (GAME-22), with "Erase" beside it; how many are kept, of at most ten; and a muted line that the notes are kept on this PC and go to the LLM with every question.
- **Erasing**: "Erase" on a note, or "Erase all", which asks "Erase every note?" with "Erase all" and "Keep them", since it can't be undone. No button is a default button (GAME-20). Once an erase is sent, the page's buttons are off until the app answers, so that no second erase names a list since changed. The answer's notes replace the list, with a line on what became of it: erased (the notes after it move up a letter), nothing erased since the notes had changed, or the notes can't be erased now. An erase that reaches no app says so and changes nothing.
- **Asked for** each time the page is opened, and as the link comes back while it is shown. The UI holds no note beyond showing it, and forgets the list as the link goes.

## Its Memory and CPU

- **The UI's targets**, and their reasons, are in `docs/app-measuring.md` "The UI Executable", measured with `scripts/measure.ps1 -Ui`. Every reading the overlay shows is measured against them, and one that changes says what it costs when it is added. The step as the overlay first draws over the game (#564) is outside the growth rule's warm-up.
- **The background app's** history is bounded ("The History"), and the readings are worked out from what it already holds, so its own targets are unchanged.
