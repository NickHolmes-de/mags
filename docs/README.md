# Mags: The Documents

Read only what a task names or needs.

- [The Brief](brief.md): what the app is for, the test every feature must pass, its phases, what is decided and carried over from the earlier project, its requirements (running on its own, the ledger and its console report, derived readings, the overlay, voice, the LLM's place, personal data), the starting point, and the open points.
- [The Background App](app.md): one executable as both the background app and the console commands, the single instance and starting with Windows, the tray icon and its menu, its states, how it shuts down, and where its parts are.
- [The UI Executable](app-ui.md): the second executable that holds the app's windows, its start and arguments, its single instance and when it runs, Mags Dark, the settings window and its pages, what of the overlay's windows is its own, and its link to the background app.
- [The Overlay's Hotkey](app-hotkey.md): the hotkey that opens and closes the overlay's interactive mode: none by default, picked in the window, checked against the game's bindings, registered on the tray's window and read through Raw Input too, and kept only once registered.
- [The Install and Its Updates](app-install.md): building a release with `scripts/pack.ps1` and what `artifacts/releases/` holds, the release workflow that packs a draft release on GitHub, installing with `Setup.exe` and how the app takes part (its install folder, Velopack's start, the locator and the folders' guard), updates (pointing `updateFeed` at a feed, when the app looks, the checks, and applying an update at the start or from the tray), uninstalling and where the data stays, and a copy run beside an install.
- [The Wiring and the Projects](app-wiring.md): how the app's parts are built and wired, and the projects the code is split into and what each references.
- [The Pipe to the UI](app-pipe.md): the named pipe the UI process talks to, who can open it, its messages and their bound, the version handshake, what is posted to the dispatcher, what the settings, the overlay, the report window and Mags's notes each add to it, the settings window's actions, and what is logged.
- [The App's Files](app-files.md): where its files live and how the ledger's file is shared, the settings, the developer's transcript of exchanges, and the app's log.
- [Measuring](app-measuring.md): how the app is measured against the brief's targets, with voice loaded, with `scripts/measure.ps1`: the growth rule, the collections, the UI executable's targets beside the game, and `voice measure`, with the reasons the measures gave.
- [CI](ci.md): the build and test workflow on GitHub's runners and what it leaves out, updating a pinned action, and the repo's settings that back the workflows.
- [The Console Commands](app-commands.md): the player's console commands, `report` and `label` among them.
- [The Ledger](ledger.md): the principles of the record, its file and how its format changes, the raw events and the context each carries, what is never kept, the sessions and entries derived from them, crashes and gaps, and where its parts are.
- [Fuel and the Legs](ledger-legs.md): the ship's fuel at its stops, a stop and its name, the legs between stops, how a leg is made, what spoils one, and the routes.
- [Contracts and the Runs](ledger-runs.md): a contract, the runs and their activities and rules, a contract's faction, running costs, the question for an unplaced entry and its labels, and spending kept apart.
- [The Measures](ledger-measures.md): the reports' measures (a run's hours, aUEC per hour, running costs over time, the fuel between stops and the fuel a leg usually takes, visits, earnings by place and a day's route) and recomputing.
- [The Recorder and the Game](ledger-recorder.md): what the recorder takes from the game: its input's cases and where each comes from, the recorder's parts, and what it does not take yet.
- [The Game](game.md): how the app finds the game's folder and channel, the game-state layer (signals, readings and the sources' trust), and the telemetry code that feeds it.
- [The Bindings](bindings.md): the tool that extracts the game's default bindings from its archive, the archive and the default profile, the generated table, the player's `actionmaps.xml` and the merge, how the input queue sends an action (through the telemetry service or as scan codes), the press types and timings, the focus check, the `send` command, and when to extract the table again.
- [The Game's Telemetry](telemetry.md): the game's local telemetry service, its status by build, how it is switched on and the setup check, the service, the connection and the run, the personal data it carries, and where its parts are.
- [The Stream](telemetry-stream.md): how the feed decodes the stream, what the stream holds, and what it does not show.
- [What the App Takes From the Stream](telemetry-signals.md): the signals and readings the app takes from the stream, the actions it takes, and how its definitions are found.
- [Recording the Stream](telemetry-recording.md): the developer's commands that watch the stream, and how to record a session and summarise it without personal data.
- [The Game Log](game-log.md): `Game.log`, its sources, the file, how the app tails it, the crew member's lines (purchases, blueprints, claims, ships destroyed, the crime stat and wounds), the lines found but not parsed yet, the lines not to parse, what the log does not show, the personal data it holds, and where its parts are.
- [Lines Worth Parsing](game-log-lines.md): the lines of the game's state the app reads and what each means: the game's phase, zones, the ship, and a death and the respawn.
- [Quantum Travel and Contracts in the Log](game-log-travel.md): the lines of quantum travel and its route line, and of contracts, which the ledger reads.
- [The Overlay](overlay.md): what the overlay does and why: the overlay's switch and its start with the game, showing only while the game is in front, the always-on and interactive modes, the panels and how they are placed, the voice panel, the conversation panel and typed questions, the status panel, the derived readings and which pass the test, where the player sees and erases Mags's notes, and its memory and CPU.
- [The Report Window](report-window.md): the UI's window that holds the report and the unplaced entries away from play: opening it, its pages and the period, labelling the unplaced entries, and the names cleaned.
- [Voice](voice.md): what voice is and where its parts are, loading voice with the app, Text Only (everything shown, nothing heard), the fixed lines and the seam a speaking voice stands behind, its failures and trying it again, setting voice up with `setup` and the Voice Files page, what voice adds to the tray, the log and the overlay, and the rules of where its code lives, beside the projects' READMEs.
- [The Allow-List and the Keys](voice-llm-allow-list.md): the fields the LLM may be sent, and the keys.
- [Checking the Answer and Its Limits](voice-llm-checking.md): how the LLM's answer is spoken unchecked, the number check's rules (what a sentence must hold, and which numbers a query's result allows), its limits, and the cost of the worst hour.
- [The Models](voice-llm-models.md): the model for each of the LLM's jobs and why, the five measuring sets and what each guards, the moments' among them, running `measure-llm` and what it counts, and the baseline a persona change is measured against.
- [The LLM](voice-llm.md): what the LLM handles and nothing else, when it is called, one exchange, what the code does with the crew member's answer (the speaker's label taken off, the reasoning held back), text from the game, and what works offline.
- [The LLM's Views and Tools](voice-llm-views.md): the ledger's views, what `query`'s description asks of the model and why, the fixed tools that left, the places' views and functions, the ship's build, and the game's actions as a tool.
- [The Game's Readings as Views](voice-llm-readings.md): the hydrogen at this burn, and the player's and the ship's state with their bands, a reading whose sign matters, the crew member's word for each, a status report offline, and their measure.
- [The Briefing](voice-llm-briefing.md): the briefing of the moment each exchange carries: where the player is and the place's entry, the ship and its maker's entry, what is left out and why, what is answered from it, what has happened this session, Mags's notes on the player, the state note of what is not well, and the situation.
- [Listening](voice-listening.md): push-to-talk with its private and shared modes, muting the voice chat, reading and picking the button, the audio, and the speech model, its pinned files and the measure of the names it hears.
- [Voice Commands](voice-commands.md): the fixed phrases and how they are matched, carrying out a command, and confirming a destructive one.
- [What the App Says](voice-callouts.md): what the player is shown, the proactive statements (what the app says unasked) and how they are turned off, the app's own phrases, Mags's moments (when he may speak unasked, the exchange that says something or nothing, its bounds and when he never speaks), and the callouts and the readings they speak.
- [The Debriefs and Text From the Game](voice-debriefs.md): the debriefs and their fallback, and text from the game spoken.
- [The Crew Member](crew-member.md): what the crew member is for, the aim the milestone Interactions and Knowledge designs from. It covers the purpose and why it is designed afresh, where its parts are, the five kinds of knowledge, the three abilities, what it does when it doesn't know, and the scenarios.
- [The Store and Its Queries](crew-member-store.md): the decisions the store rests on, its tables, the typed actions, the goals' watch, what is kept, and Mags's notes on the player.
- [The Query and the Views](crew-member-query.md): the one statement of the LLM's read-only SQL and its guards, its result and functions, and the views that are the allow-list, the universe's among them, each with what it is for and its rules.
- [The Facts and Their Sources](crew-member-facts.md): every fact the scenarios need, by kind (the universe, what the player has and wants, what is happening now, the history), with its sources, freshness and personal data.
- [What No Source Gives](crew-member-gaps.md): what no source gives, and the sources worth adding.
- [Who Mags Is](crew-member-character.md): the aim, accepted by the developer: who the crew member is (his past, what he cares about, his morals, flaws and voice), what makes a crew mate worth having and each tension with a ground rule, every rule of his speech gone through, how he is judged in play, and the choices made.
- [How the Crew Member Speaks](crew-member-speech.md): Mags's persona, how the prompts are built and what the character's set guards, the tone from the situation, never listing what he can do, what he may refer back to, goals met said unasked, their measure, and the code they need.
- [The Universe's Store](universe-store.md): the `universe` schema's file for each channel, which holds the game's data the app reads: the file, its header and format, how the extraction writes it, the places' tables in it, how the app and the console commands read it, and its memory; and the rules of every table, with what each of the ships', items', blueprints', contracts' and mining's tables keeps and why, and what is not known. The columns are `StoreTables`'.
- [The Places](locations.md): where a place is and the nearest place with a service, from a store each player builds from their own `Data.p4k` once per patch: the DataForge database, the extraction and its command, what is read and kept, the store, knowing when to update, finding a place by name, where the player is, distances, the projects' layering, and the stops named by the store.
- [The Game's Data](game-data.md): what `Data.p4k` holds that the extraction does not read yet (a ship's claim, a component's heat, fuel use and resistances, a slot's quality, other pools, a faction's other lore, a contract's other prerequisites, a legacy contract's aUEC, the givers, decay), where a ship's and a faction's text are, how the game's names join to the records, and what the archive does not hold.
- [Phase 2's In-Game Checks](acceptance.md): a frozen list of every check that needs the running game, a microphone or a listener, each marked as the log's or the developer's, and `scripts/check-acceptance.ps1`, which reports what ordinary play has evidenced of the log's. Not a gate: the developer uses the app and files what they find.
- [Decisions](adr/README.md): the ADRs, one line each.
- [Security](security/README.md): how a security requirement is written and tagged, the phases, the secret scan, the privacy scan and the starting point, with the threat model (its threats by boundary and its driving threats in documents of their own), the requirements documents (the player's data, local endpoints, the game, cloud services, the install and its updates, development) and the record of requirements met beside it.

Each project in `src/`, under `Backend/`, `Shared/` or `UI/`, has a `README.md` beside its `.csproj`: its purpose, its entry points, its folders, what it references and must not, and its tests. It points to the document here that describes its work, and to `docs/app-wiring.md` "The Projects" for the whole layering:

- [Mags](../src/Backend/Mags/README.md), the background executable
- [Mags.Core](../src/Backend/Mags.Core/README.md)
- [Mags.Game.Telemetry](../src/Backend/Mags.Game.Telemetry/README.md)
- [Mags.Game.GameLog](../src/Backend/Mags.Game.GameLog/README.md)
- [Mags.Ledger](../src/Backend/Mags.Ledger/README.md)
- [Mags.Voice](../src/Backend/Mags.Voice/README.md)
- [Mags.Store](../src/Backend/Mags.Store/README.md)
- [Mags.Places](../src/Backend/Mags.Places/README.md)
- [Mags.GameData](../src/Backend/Mags.GameData/README.md)
- [Mags.Protocol](../src/Shared/Mags.Protocol/README.md), the pipe's protocol the two share
- [Mags.Keys](../src/Shared/Mags.Keys/README.md), the API keys' store in Credential Manager the two share
- [MagsUI](../src/UI/MagsUI/README.md), the UI executable
- [Mags.DefaultBindings](../src/Backend/Mags.DefaultBindings/README.md), the developer's tool

Known shortcomings and open questions are GitHub issues (labels `limitation` and `question`), each naming the document it concerns.
