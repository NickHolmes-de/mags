# Mags: Brief

A companion app for Star Citizen, written by the developer for their own use first. It records what happens in play, works out what it means, and tells the player what the game does not: what earned money over weeks of play, what each ship costs to run, how much fuel a route takes, how long the fuel lasts at this burn, and how this run compares with the last ten. The player talks to it, and it answers and acts on their command. It reads the game's local telemetry service and `Game.log`, never the game's process. An overlay over the game and a Stream Deck are optional front ends.

## The Test for a Feature

A feature shows or says something the game does not, or saves the player a step the game makes hard. Mirroring the HUD fails the test, since the player's eyes are already on it. So does replicating a button the player's hands are already on.

## Phases

- **Phase 1: the ledger.** Every session recorded: each change of the player's balance, each ship's fuel at its stops, and the contracts taken, each kept with what was happening at the time. From that record, reports of what earned money per hour (by activity, ship and the faction that issued a contract), what each ship costs to run over time (refuelling, rearming and repairing), and how much fuel each ship uses between locations. Each report goes as far as the game's data allows, and is read in the console, so that the first phase opens no endpoint, which every process and web page on the PC could try to reach, and adds no UI framework; labelling an entry the rules can't place is a dialogue of questions and typed answers. On 4.10 LIVE first, richer on 5.0.
- **Phase 2: voice.** Spoken commands that the app carries out, spoken questions about the ledger, and spoken callouts and debriefs.
- **The crew member.** What the LLM speaks as, designed in `docs/crew-member.md` and built in four milestones, before the UI's milestones and Phase 3, with prices and shops after them once UEX says what it keeps of a request (#398):
  - the store the LLM queries, over the ledger, the places and the state now;
  - the universe: the game's own data from the player's archive, as the places are (blueprints, their recipes and the contracts that give them, ships and components, mission givers, factions, resources, and the refining methods by name);
  - what the log tells: contracts, purchases, blueprints received and losses;
  - the notebook and goals: what the player tells it and wants, the shopping list, the collecting list worked out as a recipe less what is held, and goals met said unasked.
- **The UI's milestones.** The app's windows, settings and installer, so that a player meets one app and starts one thing:
  - choosing the UI: the technology for the app's windows, proven by a placeholder settings window and a placeholder overlay;
  - package and install: an installer that puts the app on the PC and keeps it current, and nothing the player sets;
  - the settings: the app's configuration in its own windows, in place of the console commands.
- **Phase 3: the overlay.** The app's own window: the report, read away from play in a normal window that takes all input, the labels included, and derived readings drawn over the game in a window of its own, never inside the game, its window or its frames, since that means loading code into its process (GAME-14). Its process is ADR 0043's.
- **Phase 4: front ends.** The Stream Deck, showing derived readings and the voice controls.
- **Phase 5: extending capabilities.** Plans across places, worked out in code from the crew member's store: a route that gathers a shopping or collecting list, with the fuel stops it needs.
- **Publishing**, to other players, is decided once the developer has checked the report against their own sessions (#25) and judges the ledger worth it, and after CIG's support has been asked about the app in writing (#149, #150).

## Decided

Carried over from the earlier project, a Stream Deck plugin for the game kept in a private repo ("Starting Point"), each restated here where it is named, with its origin:

- **C# on .NET with NativeAOT**: native executables, so that it uses little memory, starts fast, needs no runtime installed, and calls Windows directly (from its ADR 0001; ADR 0001 here). The app is one background executable, with one UI executable beside it that only the background app starts (ADR 0043).
- **Nothing touches the game's process**: no injection, no reading its memory, so that Easy Anti-Cheat has nothing to object to (CLAUDE.md "Ground Rules").
- **The game's local telemetry service first**, with `Game.log` and assumed state for what it lacks, through one game-state layer (from its ADR 0008; `docs/game.md` "The Game-State Layer").
- **gRPC without a package**, with the telemetry definitions read out of the game's executable (from its ADR 0009; ADR 0004 here).
- **The game found from its running process** (from its ADR 0005; `docs/game.md` "Finding the Running Game"). This app watches the process itself, since no Stream Deck app tells it when the game starts and stops.
- **The default bindings extracted from the game's archive** (from its ADR 0004; `docs/bindings.md` "The Tool"), for sending actions as scan codes where telemetry takes none.

Decided for this app:

- **Nothing extracted from the game's archive is committed or shipped**, the default bindings' table aside: each player builds the game's data from their own `Data.p4k` on their PC (`docs/locations.md` "The Store"), so that the repo and the executable hold none of CIG's data and an answer matches the build the player plays.

## Requirements

### Runs on Its Own

- **A background app** with a tray icon, started with Windows. It works whether or not a front end is connected, so that no session goes unrecorded.
- **While the game is not running**, it checks for the game's process every 5 seconds and does nothing else.
- **While the game runs**, it reads the telemetry stream and tails `Game.log` throughout, since the ledger needs every session. The stream is about 5 KB a second.
- **Targets to measure against**, each measured on its own:
  - **Memory never grows over a session.** What is loaded stays loaded while it is needed, and is not loaded and freed again and again, so that the app's memory is flat however long it runs. This matters more than how small it is.
  - **Few garbage collections**: the code that runs throughout, such as reading the telemetry stream and tailing `Game.log`, allocates little, so that the collector seldom runs.
  - **Under 0.5 % of one core while recording**, with voice loaded.
  - **Voice's memory is the app's**: its two models, about 720 MB, are loaded as the app starts and held until it exits. A part of voice the player switches off stays loaded until the next start, and one switched on loads once, so that nothing of voice is freed and loaded again within a run. Which parts can be switched off is for `docs/voice.md` "Loading Voice" to say. This is a voice app, in and out, so this cost is accepted. A feature that adds to it says by how much in its ADR or document.
  - **The UI process** runs only while one of its windows is shown (ADR 0043). With the overlay shown beside the game, it has targets of its own (`docs/app-measuring.md` "The UI Executable"): memory that does not grow once the overlay has settled, under 0.5 % of one core while its reading does not change, and a working set of at most 150 MB.

### The Ledger

The record of what play earns, what it costs and what it uses.

- **Record wide from the start**: the recorder keeps every field a planned report needs from the first session, even where the report waits for better data, since what was never recorded cannot be recomputed.
- **Each change of the balance** (`actor.state.uec_balance`) is an entry: its time, the amount, and the context: the session, seated or on foot, the ship's class, the zone from `Game.log`, and on 5.0 the operator mode, the location and the tracked contract.
- **Each ship's fuel**, hydrogen and quantum, is kept at each departure, arrival and refill, with the ship and where it was: the zones and the quantum jump's destination from `Game.log`, and on 5.0 the location. Stops and refills are enough to work out a leg's fuel, and keep the record small.
- **Each contract** is kept as it is taken and as it ends, with the faction that issued it wherever the game names it, so that its reward and costs can be credited to that faction.
- **The raw events are kept, append-only, and the reports are derived from them**, so that a better attribution rule can recompute the whole history.
- **On disk, the events are one append-only file of JSON lines**, written with source-generated `System.Text.Json`, and loaded whole to derive the reports. This needs no package, stays AOT-clean and is readable in any editor. A session adds a few hundred records, with fuel kept at stops and refills rather than at every change, so years of play load in well under a second. A torn last line after a crash is detected and set aside. SQLite is reconsidered only if loading ever takes noticeable time.
- **A session** runs from joining a server to leaving it, from `Game.log`'s phases.
- **A run** groups entries into one activity: a trade's purchase with its sale, a contract's costs with its reward, a mining trip's costs with the later sale of its refined ore, which can be sessions later. Rules do the grouping. An entry the rules cannot place is asked about once, and the answer is remembered, so that the player labels each kind of entry once.
- **A ship's running costs** are what it costs to refuel, rearm and repair it. Each is kept against the ship, and also counts against the run it falls in, so that a run's profit is net of what it cost the ship.
- **A leg** is travel from one stop to the next, with the fuel of each kind it used. A stop is what the data can tell and name: on 4.10 a landing or a quantum arrival, named by the jump's destination, since the zones name no place; on 5.0 a location.
- **Spending that is no activity's cost**, such as buying armour, is kept apart from the runs.

The reports:

- **aUEC per hour**, with its spread across runs, by activity, by ship, and for contracts by the faction that issued them, so that a slow, large profit and a fast, small one compare fairly.
- **Each ship's running costs over time**, by kind (fuel, ammunition, repair), and per hour flown, so that what a ship costs to keep shows beside what it earns.
- **Fuel used between stops**, by ship and route, with its spread across the legs flown, so that the fuel a trip needs is known before it starts.

**In Phase 1 the reports are read in the console.** `mags report` prints them, and `mags label` asks about each kind of entry the rules cannot place. The tray menu opens the report in a terminal. So Phase 1 opens no endpoint and adds no UI framework. The overlay's phase gives the report a window.

### Derived Readings

Values the game does not show, for the front ends and for speech:

- This session's aUEC per hour, the current run's profit or loss, the last sale's result.
- Minutes of hydrogen fuel left at the current burn rate.
- The fuel a leg usually takes in this ship, from the legs flown before, against what is in the tank.
- Others are added when a front end needs one, each passing the test above.

### The Overlay

From Phase 3, the app has a window of its own, with two faces:

- **The report window**: a normal window, read away from play, which replaces the console's report. The entries the rules cannot place are labelled here, away from play.
- **The overlay**: derived readings and what the app hears and says, over the game, in a window that is transparent and always on top. It shows over the game in borderless windowed mode only, since nothing draws over an exclusive-fullscreen game. It has two modes (`docs/overlay.md` "The Modes"):
  - **Always on**: it only shows, lets every click through and never takes the focus.
  - **Interactive**: opened and closed by the player with the overlay's hotkey, it takes the mouse and the keyboard as any window does, so that the player can type a question and scroll back. A typed question carries out no action in the game. The focus goes back to the game as the mode closes.
- **Never drawn inside the game**: nothing goes into the game's process, its window or its frames, since drawing into its frames means loading code into its process (`CLAUDE.md` "Ground Rules").
- **Its own process**, the UI executable, which also holds the settings window, runs only while one of its windows is shown, and is started only by the background app, so that the background app keeps its targets and the player starts one thing (ADR 0043). It is a facade: it takes what it shows from the background app, and sends each change to it, over a named pipe that only the player's account can open. Its windows are Avalonia 12, with Direct2D and DirectWrite the overlay's fallback.
- **It shows only what passes the test**, so that the overlay never repeats the HUD.
- **A switch for the whole overlay**: off, the UI process doesn't run for it. On, the overlay starts and ends with the game, and shows only while the game is in front (`docs/overlay.md`).

### Voice

- **Push-to-talk**, on a button the player picks: a HOTAS button, a key, or a Stream Deck key. The app reads the device itself, as voice-command tools do, never the game.
- **Two push-to-talk modes**, each on a button of its own, since a player often has a voice chat such as Discord open on an open mic. **Private**: the app mutes the chat while the button is held, so that the others hear neither the command nor the answer. **Shared**: the chat is left open, so that the others hear the command. The answer plays only to the player in both modes, unless the player picks a playback device that a mixer routes into the chat too (`docs/voice-speaking.md` "Where the App Speaks"). The app mutes the chat by holding down the chat's own push-to-mute key, never touching its process (`docs/voice-listening.md` "Muting the Chat").
- **Commands**: a fixed list of phrases for common and urgent commands, recognised locally, so that they are instant and work offline. Every other phrasing goes to the LLM, whose tools are the game's actions, the ledger's queries, and the places from the player's own game data (`docs/locations.md`).
- **Speech-to-text runs on the PC** (ADR 0013): `whisper.cpp` on the CPU, in the background app's process, with the `base.en` model and a prompt of the game's words, so that the GPU is left to the game and the player's voice never leaves the PC. Beside the game it turned every made-up command and question into the right text in about a quarter of a second. The fixed phrases are matched on its text in code.
- **It acts only on the player's command**, never on its own judgement, so that it stays a voice-command tool and not automation.
- **One command, one action**: each command maps to exactly one game action, so that the app never plays many inputs for one, which CIG's ban on macro software most plausibly means (GAME-15). One utterance may hold several commands, such as "deploy the gear and enable VTOL", each carried out as its own.
- **Destructive actions** (eject, self-destruct, and the like) are confirmed by voice before they are sent.
- **Speaking**: fixed callouts are prerecorded clips, so that they play at once. Dynamic text, such as an answer or a debrief, goes through text-to-speech.
- **Text-to-speech runs on the PC** (`docs/voice-speaking.md` "The Speaking Voice"): Kokoro v1.0 with its `bf_isabella` voice, through sherpa-onnx, loaded as the app starts, so that a player needs no account or key beyond the LLM's. The fixed clips are made by the same voice, so that callouts and answers sound alike. A lexicon of the game's words is kept beside Kokoro's, since a word in neither would be dropped, and numbers are written out in words before they are spoken.
- **Quiet by default**: rules decide when it speaks, not the LLM, so that it does not chatter. At a moment the rules open, the LLM decides what the crew member says, or that he says nothing (`docs/voice-callouts.md` "Mags's Moments").

### The LLM's Place

- **Where language is the problem**: spoken commands, questions about the ledger and about where a place is, and debriefs.
- **Its facts and figures are only what the app gives it.** A fact the player's game data settles, such as a price, a stat, where a thing is sold or mined, which part or ship is better on a figure, or where a place is, comes from that data, which the code reads (`docs/locations.md` "The Store"), never from the model's memory, so that it matches the build they play.
- **Lore and opinion are the crew member's own.** He may speak from the verse's history, its factions and what a place, ship or trade is like, and give his own opinion, said as hearsay or opinion and never with a figure, so that he is worth talking to where no data answers (`docs/crew-member-speech.md` "The Persona"). The verse's facts come from the game's text or are said as rumour. Where a view holds the answer, he queries it.
- **His own past is his to tell**, within `docs/crew-member-character.md` "His Past", never with a figure, since his stories are the character.
- **It never does the arithmetic.** It calls the ledger's queries as tools, and the code computes every figure it gives the LLM, which is asked to say each as given. Its answer is not checked in the app; `measure-llm` reports a figure no result held (`docs/voice-llm-checking.md` "Checking the Answer").
- **Never on the path of an urgent callout**, since its round trip takes seconds.
- **Everything else works without it**, offline or without a key.
- **The crew member** is who the LLM speaks as. It is to know the universe, what the player has and wants, what is happening now and the history, and to answer across them. It is also to keep the player's goals and lists, and to speak when a goal is met. That aim is in `docs/crew-member.md`, which the milestone Interactions and Knowledge designs from.

### Personal Data

The stream holds the player's balance and ship ID, and on 5.0 their name, location, crime stat and contract. `Game.log` holds their handle, account IDs and server addresses.

- **The ledger is personal data**: kept on the PC only, never committed. Tests use made-up events.
- **The app's log** holds what happened and no values, as the earlier project's does.
- **What goes to the LLM** is an allow-list of fields, so that sending a field is a decision and not a default: the player's words and today's date, and from the ledger's queries the activity, the ship, the faction, the stops, a run's date and the rounded figures, and from the game's readings the player's and the ship's state as rounded figures and bands, the character's vitals only in the answer to a question about them. Never the balance, the time of an entry or a session, a contract's ID or title, the handle, an account or character ID, a server or a shard (`docs/voice-llm-allow-list.md` "The Allow-List").

## Starting Point

Copied from the earlier project, at the commit `.local/sources.md` names. That file gives the project's local path and commit, and is not committed, so that the private repo is not named here. The import's commit message says only that the code comes from the earlier project.

- **Code**: `Game/Telemetry/`, `Game/GameLog/`, `Game/Bindings/`, `Game/Input/`, `GameState/`, `Logging/`, `Scheduling/`. The game detection is rewritten, since it took the game's start and stop from the Stream Deck app (its ADR 0007).
- **Documents**: `telemetry.md`, `game-log.md`, `game.md` and `bindings.md`, with what concerns the Stream Deck taken out.
- **Tooling**: `scripts/check.ps1`, `Directory.Build.props` with the version stamp, and the analysers' settings.

- **Before anything is copied**, each file is read for anything about the developer or their PC (names, paths, hardware, game account names, dates of play), since this repo is public, and what is found is taken out or made generic.

The earlier project is frozen, and stays as the reference.

## Open Points

Each needs a decision before the work that depends on it. Recommendations in brackets.

- **The LLM**: Claude through the Anthropic API. How the app calls it is decided (ADR 0012): with `HttpClient` and source-generated `System.Text.Json` in the main app, as ADR 0004 does for gRPC, without the Anthropic C# SDK, which fails under NativeAOT. The model for each job is chosen by measuring once its calls are built (#142, #143), from Claude Haiku 5.5 for an exchange and Claude Sonnet 5.5 for a debrief (`docs/voice-llm-models.md` "The Models"). [Keep Haiku 5.5 for an exchange unless it picks the wrong queries.]
- **Actions on 4.10 LIVE**, which takes none through telemetry: [scan codes from the player's bindings, as the earlier project sends them.]
- **CIG's terms**: the Terms of Service forbid "macro" software, and the EULA forbids unauthorised software that collects information from the game, with neither defining what it covers and CIG approving no tool by name (`docs/security/the-game.md` "CIG's Terms"). Sending actions is decided (#149): each spoken command maps to exactly one game action, and one utterance may hold several commands (GAME-15). Reading the telemetry, `Game.log` and the game's files is decided (#150): it goes on, for the developer's own use. Before publishing, CIG's support is asked in writing about both, and about the app reading each player's archive for the places (`docs/locations.md` "The Store"), its open entries alone (GAME-18).
- **The overlay's rendering**: decided (#31, ADR 0043): Avalonia 12, as for the app's other windows, with Direct2D and DirectWrite as the fallback if Avalonia's overlay costs more beside the game than the developer accepts. The developer's own Vulkan engine is not used: it is not known to build under NativeAOT, a Vulkan device costs memory beside the game, and using it means publishing it.
- **Easy Anti-Cheat and the overlay**: a transparent window kept on top of the game touches nothing of the game, but it is also the shape cheats' overlays take. Decided (#32): the published stance was read and nothing in it objects (`docs/security/the-game.md` "A Window Over the Game"), so the overlay is built, for the developer's own use, as a window of its own process that touches nothing of the game's (GAME-14), with what remains accepted as a risk (R18). The report window stays usable on its own, on a second monitor, so that the overlay can be turned off without losing the report. Before publishing, CIG's support is asked in writing about it with the other points under "CIG's terms".
- **The name**: [check for a clash with an existing Star Citizen tool before publishing.]