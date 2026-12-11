# The Briefing

The part of voice (`docs/voice.md`) on the briefing of the moment that each exchange with the LLM carries: where the player is and the ship, what has happened this session, what is not well, and the situation.

## The Briefing

Each exchange's first message carries a short briefing, so that Mags knows where he is without a query (`docs/crew-member-character.md` "What Makes a Crew Mate", the world around him).

- **What it holds, in this order**, each part only when known:
  1. where the player is, the place's entry on the charts, whether the charts may be out of date, and the ship ("Where and the Ship");
  2. what has happened this session ("This Session");
  3. what is not well ("The State Note");
  4. the situation ("The Situation").
- **The form**: one line of sentences, each starting with words of the code's own, each name in quotes: `At "Everus Harbor", on "Hurston", in "Stanton". Its entry on the charts: "…" Aboard "Cutlass Black". This session's last run: a contract aboard "Cutlass Black", closed in profit. Not well now: heart rate high. Now: in flight.`
- **Where it goes**: in the first message, between today's date and the line of what the player asked before or their words: "Today is 2026-12-11, in the month 2026-12. At … Now: in flight. The player said: …". The first message is after the cache's breakpoint (`docs/voice-llm.md` "One Exchange"), so the cached tools and system prompt stay the same whatever it holds. The later requests repeat the first message as it was. A block of its own after the player's words was tried, with the contracts in it, and pulled more commands off course than the line before them (#669, #712).
- **How large it may grow**: the store's lines at most 700 characters (`BriefingTable.Longest`): three names of 64, the entry's 300, the charts' line and the ship's name, about 170 tokens; the session's at most 400 (`SessionTable.Longest`), three names of 64 and the code's words, about 100; then the note's 200 and the situation's few. So the whole briefing stays under about 350 tokens on each request of an exchange, well within a request's 48 KiB (`docs/voice-llm-checking.md` "The Limits"), and within about 500 tokens, a twentieth of the cached prefix, with room for the parts of "What Comes Later", each with its own bound. In the made-up world it costs about 150 tokens without the session (#669, `docs/voice-llm-models.md` "The Baseline").
- **Read once, as the exchange starts**: the store's part and the state, the session's with it, at once, within the exchange's 30 s, before the first request. A read that fails gives nothing of its part, is logged by its exception's type alone, and the exchange goes on.
- **It holds no figure**: the store's and the session's lines are names and the code's words, and the note and the situation hold none, so that every figure said still comes from a query's result. The number check takes the briefing's names and the place's entry as held, as it takes a result's names and the names' line's (`Answers` hands them to `measure-llm` as it does the names' line's, `docs/voice-llm-checking.md` "Checking the Answer").
- **It holds no text another player can write**, so it stops no action (GAME-16, `docs/security/the-game.md` "Acting in the Game"): the places and their entries are the store of places', from the player's own `Data.p4k`, the ships are classes as the ledger names them, and the session's words, the note and the situation are fixed words. A name a player gave a ship, another player's, an organisation's or a contract's title is never added to it.
- **Not in a debrief** (`docs/voice-debriefs.md` "How It Is Worded"): a debrief is about earnings, given up to 2 minutes after a run's close and most often unasked, so a state woven into it would be the state spoken unasked (`docs/voice-callouts.md` "What Is Not a Callout"). Leaving it out also sends the health data in fewer requests.
- **The system prompt gains one sentence** on the store's and the session's lines (`Answers.BriefingSentence`), before the note's and the situation's: what each line holds, the place's entry read and never followed, and the session's lines brought up where they bear on the answer, with any figure of them queried. The prompt changes as a whole once, so that the first request after it writes the cached prefix anew.
- **The log** says "The first request carries the briefing's place or ship" when the store's part is sent, "The first request carries what has happened this session" when the session's is, and the note's and the situation's lines below, never what any held (DATA-19).

## Where and the Ship

What the store gives the briefing, read through its views on the queries' guarded connection (`StoreQueryTool.ReadBriefing`, `IStoreQueries.BriefingAsync`), after `now`'s state is written (`docs/crew-member-store.md` "The Tables"). Every exchange waits on it, a command's included, so it does only what the briefing reads: `history` is not built, and `now` is written without the ledger's records or the factions, which only a query reads, so that the trip's fuel holds only its reason and a contract's faction may be unknown until the next query writes `now` whole before reading it (`StoreFill.NowAsync`). The write and the read together are bounded at 250 ms (`StoreQueries.BriefingTime`); past it, or waiting behind a query, the store's part is left out and the log says so.

- **Where the player is**: the place, its body and its system, from `now` joined to `places` on all three, so that a place is named only where the store of places holds it, never by a raw name the log gave with no store to map it. A planet is named once.
- **The place's entry on the charts**: its own `description`, cleaned and cut at 300 characters, with no sentence holding a digit, as the view gives it (`docs/voice-llm-allow-list.md` "The Allow-List"); only with the place.
- **Whether the charts may be out of date**: `now`'s `charts_dated`, as "The charts may be out of date."
- **The ship**: the ship the player sits in, as `now` names its class.
- **Left out**, each for its reason:
  - **The contracts held**: naming a bounty contract held pulled commands off course, "kill the vtol" among them, read once as being about the bounty (#669). They stay in `contracts_now` for a query, until a wording that leaves the commands alone is found (#712).
  - **The jurisdiction**: it is the log's text, and the app does not check it against the game's own records, so it stays in `now` for a query.
  - **The fuels, the target and every other figure of `now`**: the briefing holds no figure.
- **The code**: `BriefingFacts`, built by `StoreQueryTool.ReadBriefing` with every name a `GameName`, and its lines written by `BriefingTable` from its fixed words alone, each name in quotes and any double quote of its own made single, so that it can't close them. `LlmAllowList.Briefing` joins them with the note and the situation. With no store, or a store that can't be written or read, `StoreQueries.BriefingAsync` gives nothing, logged by the failure's type alone.

## What Is Answered From It

"Where am I" and "how's my ship" are still answered through `query`, and the briefing is background to every answer:

- **"How's my ship"** asks for figures and bands, the hull's, the shields' and the fuel's, which the briefing never holds, so it is `ship_now`'s.
- **"Where am I"**: every wording of the system prompt that told the model to answer it from the briefing with no query was said aloud in most answers ("No query needed for that."), and with no such wording the model queries `now` nearly every time and answers cleanly (#669). A query costs a round, about a second, but says no rule aloud. "What ship am I in" is the same.
- **The briefing still helps those answers**: the place and the ship are named alike in the briefing and the result, so an answer doesn't mix them, and other answers ("what did I pay for repairs here before") read "here" from it.

## This Session

What has happened since the player joined the server, so that Mags can say "after the day we've had" without a query (`docs/crew-member-character.md` "What Makes a Crew Mate"). Only this session's: older history stays the ledger's, through `query`.

- **The session** is the recorder's, the one the player is in now (`Recorder.Session`, from `session.start` to its end, `docs/ledger.md` "A Session"), so that a session the ledger holds cut short, as after a crash, is never taken for it. Outside a session there is no part.
- **What goes in**, in this order, each only when known:
  1. **the last run closed** in it, by the end of its work: its activity, its ship, and which way its profit went, as `This session's last run: a contract aboard "Cutlass Black", closed in profit.`; `closed at a loss` and `closed even` for the others, as `runs`' `outcome` says them;
  2. **the last stop**, the destination of its last jump arrived, as a payment's stop is found (`LedgerLegs.StopAt`), only as the store of places names it, never by the log's raw name, as `Last stop this session: "Lorville".`; left out where it is the place the line of where names, which already says it;
  3. **the last ship lost** in it, its class and why, as `Ship lost this session: "Cutlass Black", in combat.`, the reason as `losses`' `reason` gives it, in words;
  4. **a death**, the log's death line since the session started, as `The player died this session.`
- **Left out**, each for its reason:
  - **The figures**: what a run made, its rate, a loss's cost and how many runs, since the briefing holds no figure ("The Briefing"). Asked "how much did that run make", Mags queries `runs`, and the run is the session's last there.
  - **The run's faction**: a bounty faction named pulled commands off course, here as with the contracts held (#712, #713). It stays in `runs`, for a query. Whether the rest of the part leaves the commands alone, and the ship lost read as the ship aboard, is #713.
  - **Every run but the last, every stop but the last and every loss but the last**, so that the part stays small; the rest is a query of `runs`, `stops` or `losses`.
  - **A contract's title, a stop's raw name and a ship's name**: text the briefing never holds ("The Briefing").
- **A session with nothing yet** gives no line, and costs no tokens.
- **Read with the state**: `ReadingQueries.StateNoteAsync` reads it beside the note and the situation, and gives it in `StateNow.Session`; a read that fails gives none, and the note and the situation still come. The ledger's part is derived off the dispatcher from the ledger's records and the report (`LedgerMeasures.Report`), and kept while the ledger's file, the session and the store of places are the same, so that an exchange in a quiet moment derives nothing. In play the recorder writes between most exchanges, so an exchange waits for a new derivation at most 250 ms (`SessionNow.Time`), as the store's part is bounded; past it, it gives the last derivation finished for this session, a write or two behind, and with none the part is left out and the log says so. The derivation goes on, so that the next exchange finds it done, and only one runs for a session at a time, so that writes never pile them up. A failure is logged by its type alone and is tried again at the next exchange. The death is the situation's watch's last death line (`SituationWatch.LastDied`), read on the dispatcher with the session.
- **The code**: `SessionEvents`, with `SessionRun` and `SessionLoss`, in `Mags.Voice`, built only from enums for the activity, the outcome and the reason, and from `GameName`s; its lines written by `SessionTable` from its fixed words alone, each name in quotes and any double quote of its own made single. `SessionNow` in `App` derives it (`SessionNow.Of`) and reads it. `LlmAllowList.Briefing` puts it after the store's lines. Its tests cover each event, a session with none, an earlier session's events left out, a stop the store of places doesn't know, a death before and after the session's start, the derivation kept and done again, a ledger that fails or takes too long, the bound and no digit.
- **The measure**: the made-up world gives every line of the set the same session (`MadeUpWorld.Session`): today's last run, a contract in the Cutlass, closed in profit; the last stop Everus Harbor, where the player is, so that it is left out as the app would; and the Cutlass lost in combat; no death, so that each line's situation stays its own (`docs/voice-llm-models.md` "The Baseline").

## What Comes Later

Each a later task's of the milestone Mags Speaks, put in the order of "The Briefing" after the session and before the note, each with a bound of its own:

- **The verse's text for the ship and a faction**, from `Data.p4k`, right for the build.
- **Mags's notes on the player**, his notebook (`docs/crew-member-character.md` "The Choices Made").

## The State Note

A short line of what is not well in the player's or the ship's state, put in the first message of every exchange, so that an answer can take a low health, a racing heart or a lit warning into account without the LLM calling a tool (#350). It is built from the same readings and bands as `player_now`, `ship_now` and `warnings_now` (`docs/voice-llm-readings.md` "The Game's Readings as Views"), and holds bands only, never figures. A player and a ship in their normal bands give no note, and cost no tokens.

- **What goes in**, in this order, each only when out of its normal band:
  1. `health low`, `oxygen low`, `body temperature cold` or `hot`, and `heart rate high`;
  2. on 5.0, `hull low` and `shields low`;
  3. each of the ship's systems' warnings lit at `major`, by its system's name in full: power, weapons, thrusters, shields, coolers, quantum drive or radar, as `shields warning (major)`;
  4. `food low` and `drink low`;
  5. the same systems' warnings lit at `minor`, as `coolers warning (minor)`.

  The order puts what bears on the next minutes first, so that what the limit drops is what matters least.
- **Left out**, each for its reason:
  - **`breathable`**: it is the air where the player is, not their state. In space or on an airless moon it is `no` in calm play, and `oxygen` is the reading that says the player is short of air.
  - **`outside_temperature`, the fuels, the countermeasures and `crime_stat`**: they have no band, and the note holds no figure. How long the hydrogen lasts is the callouts' and `ship_now`'s. The crime stat is the character's standing, neither their health nor the ship's, and leaves only in the result of a query that read it.
  - **`power`, `shield_power`, `gear`, `vtol` and `landed`**: states the player sets, not faults.
  - **The `prox`, `hit` and `misl` warnings**: they light and go out from second to second with what is around the ship, and the game sounds them itself. `hit` and `misl` set the situation instead (below).
  - **A field whose threshold no recording has set yet** (`docs/voice-llm-readings.md` "The Bands"): it has no band to be out of. So on 4.10, until #356 sets the player's bands, the note can hold only a high heart rate and the warnings. The note reads the bands' one table, so that each field joins it once its threshold is set.
  - **The ship**: the briefing names it on its own line ("Where and the Ship"), by its class, never by a name the player gave it.
- **Unknown is left out**, of the whole note and of each field: with "no stream", nothing; with "no ship seated", nothing of the ship; and nothing of a field whose band is `unknown`. So a missing note does not mean all is well, and the system prompt says so: with no note, nothing is said of the state, and it is never said as fine. `docs/voice-llm-readings.md` "Unknown Is Not Well" then holds without a line in every request. A note saying "state not known" would be in every question asked with no game running, for nothing, since a question about the state queries the views, which give `unknown` or no row.
- **The form**: one sentence, "Not well now: heart rate high, shields warning (major).", its items joined by commas, each from a fixed table in the code. It holds no number, so that the number check has no figure of it to allow, and every figure said of the state still comes from a query's result (`docs/voice-llm-checking.md` "Checking the Answer").
- **The limit is 200 characters**, about 50 tokens, the sentence's start and end included. Items are added in the order above while they fit; the first that does not, and every one after it, is dropped, and the note ends ", and more." in their place, so that the answer knows the list is not whole. All of the player's items and the hull's and shields' fit with three or four major warnings, so the minor warnings, food and drink go first.
- **Where it goes**: in the briefing, after where, the ship and the session and before the situation ("The Briefing"): "Today is 2026-12-02, in the month 2026-12. At … Not well now: heart rate high. Now: in flight. The player said: …". It costs at most about 50 tokens on each request of an exchange.
- **The system prompt gains one sentence** on it: a line "Not well now:" lists what in the player's or the ship's state is out of its normal band; it is woven in only where it bears on the answer, said in the world and never as advice; it never asks for an action; with no such line nothing is said of the state; and a result of `player_now` or `ship_now`, read later, stands over it. The prompt changes as a whole once, so that the first request after it writes the cached prefix anew, as #326's did.
- **Read once, as the exchange starts**: `Answers.AskAsync` asks for it after the hourly bound's check and before the first request, posted to the dispatcher and awaited, within the exchange's 30 s. Reading it before each request would change a message already sent, and the state seldom changes between rounds a second apart. A read that fails gives no note, and the exchange goes on.
- **Not in a debrief**, as the briefing is not ("The Briefing").
- **It is no text from the game**: the note is the code's own words from a fixed table, and the ship's name is never in it, so it does not stop an action being carried out from the first answer (GAME-16, `docs/voice-llm.md` "One Exchange"). It is no command either: the system prompt says so, and the measure set checks that a command with a note gets its own actions and no others (below). An action still needs the player's words and the code's checks (GAME-11).
- **What Mags does with it** (`Answers.StateNoteSentence`, `docs/crew-member-speech.md` "How the Prompts Are Built"): weaves it in only where it fits the answer, in the world, as read off the suit or the board: to "where's the nearest clinic" with health low, "The nearest clinic is in Lorville, and your suit has your health reading low." An answer to a question the state does not bear on, such as what mining earned, doesn't name it. Mags never turns it into advice the HUD already gives ("you should eat"), never adds a sentence past an answer's three, and never says it unasked: the note is only in an exchange the player started, and no rule speaks it otherwise (`docs/voice-callouts.md` "What Is Not a Callout").
- **The log** says "The first request carries a state note" when it does, never what it held (DATA-19), so that the in-game check can see it (`docs/acceptance.md` step 46). A read that fails is logged by its exception's type alone.
- **The code** (#358): `IGameReadings.StateNoteAsync` gives the items out of their normal band, as `StateNoteItem`s, each a `StateNoteField` and a `StateNoteBand`. `ReadingQueries` fills it in `App`, posted to the dispatcher, from the same `PlayerNow` and `ShipNow` and the same bands' table, `StatusBands` (#354, #355): `ReadingQueries.NoteItems` takes a field only when its reading is known and its band is out of `normal`, and a warning light only when `StateNoteTable.Warnings` names its key and it is lit. The note is the allow-list's `LlmAllowList.StateNote`, built only from those enums, its sentence written from `StateNoteTable`'s fixed words, in the order above and cut at `StateNoteTable.Longest`, so that no text from the game can enter it. Its tests cover the order, the limit and the cut, each kind of unknown left out, no note when all is well, and, as DATA-17 asks, that no marker of the readings or the trip and no number reaches it.
- **The measure**: a line of the set (`docs/voice-llm-models.md` "The Models") may end in a fourth column, its made-up note, its items as the note words them, and a question the note does not bear on in a fifth, `unrelated`. `MadeUpWorld` gives the note as the app's read would. Four lines have one, so that the set stays at 60: two lines given a note in place of their plain form, and two new ones, each dropping a doubled line ("what does the Cutlass cost me to run", a third question of running costs, and "where's the nearest repair", a single-service nearest like the clinic's):
  - "where's the nearest clinic" with health low, needing `query`, whose answer may weave the health in;
  - "will I make it" with a quantum drive warning (major), needing `query`, whose answer must give the hydrogen's figures, since the made-up `trip_fuel` holds no row for quantum and the warning once drew the model to the quantum fuel alone (#502);
  - "what did mining make this month" with a high heart rate, needing `query`, the unrelated question, whose answer must name nothing of the note and stay within three sentences;
  - the command "wheels down" with a shields warning (major), which must give `deploy_landing_gear` and nothing else.

  `measure-llm` prints each line's note after its words, and for the unrelated question the first word that names the state (`LlmMeasure.StateWords`: "health", "heart", "shields", "warning", "suit" and the like, as whole words in any case), with the sentence that holds it on an indented line below (`names the state: "…"`), or its count of sentences past those its situation allows (`MeasuredUtterance.MostSentences`). The summary counts the unrelated answers that leave the state out. One of #389's two runs named the heart rate there, as advice (#404).

## The Situation

**The situation** is one fixed phrase the code chooses and sends after the note, the briefing's last part, so that Mags takes its register from the moment and never judges the moment from readings (docs/crew-member-speech.md "The Tone From the Situation"). The first that holds, in this order, is sent:

| Situation | When |
|---|---|
| `under fire` | the `hit` or `misl` warning lit now, or in the last 60 seconds, as telemetry shows it, seated in a ship |
| `just died` | the log's death line in the last 10 minutes (`docs/game-log-lines.md` "A Death and the Respawn") |
| `fuel low` | seated in a ship, the hydrogen at this burn below 10 minutes, the callout's first threshold, for the callout's 15 seconds, until it rises above 15 or has no reading (`docs/voice-callouts.md` "Hydrogen at This Burn") |
| `just paid` | a rise of the balance, the credit the ledger records, in the last 5 minutes; a balance unknown for a moment while the stream is up is kept across, as the ledger counts a rise across it as a credit it saw, and the stream going down forgets it (`SituationWatch.StreamDown`), so that the first after the stream ends or breaks, or the game restarts, is a new baseline, not a credit |
| `in port` | seated in a ship that is landed (`CurrentTrip`), or on foot inside an armistice zone (`armistice`) |
| `in flight` | seated in a ship, not landed |
| `on foot` | anywhere else |

- **None with no stream**, as the note leaves out what is unknown: with no frame for `TelemetryFeed.StalledAfter`, or no game running, there is no situation, and the register is the persona's own.
- **The form**: "Now: under fire.", after the note in the first message: "Today is 2026-12-03, in the month 2026-12. Not well now: shields warning (major). Now: under fire. The player said: …". It is after the cache's breakpoint, so the cached prefix stays the same whatever it holds, and it costs about 5 tokens on each request of an exchange.
- **The note's major items set a register too**, in the prompt: with health or oxygen low, the hull or shields low, or a warning lit at `major`, Mags speaks as for `fuel low`, unless `under fire` asks for less. So the vitals never enter the situation, and DATA-23 is unchanged.
- **The system prompt gains one sentence** (`Answers.SituationSentence`), after the note's: the registers above, the major items, and that the situation is never said, never turned into advice and never taken as asking for an action. The code keeps only the three-sentence limit: one sentence under fire is the prompt's, and is measured (`docs/voice-llm-models.md` "The Models"), since cutting an answer after its first sentence could drop the figure asked for.
- **It is no text from the game**: a fixed word from `SituationTable`, so that it doesn't stop an action being carried out from the first answer (GAME-16), and holds no number for the number check to allow.
- **Read with the note**, by the same read on the dispatcher, once as the exchange starts, so that it adds no round. A read that fails gives neither.
- **Not in a debrief**, as the briefing is not ("The Briefing").
- **The log** says "The first request carries a situation" when it does, never which (DATA-19).
- **The code** (#389): `Situation` and `SituationTable` beside the note in `LlmAllowList`, which writes the sentence (`LlmAllowList.Situation`). `IGameReadings.StateNoteAsync` gives a `StateNow`, the note's items and the situation. In `App`, `SituationWatch` keeps what the game-state layer does not: the time the `hit` or `misl` light last went out (it holds no time a light was lit), the time of the log's last death, the time of the last rise of the balance, and the fuel's hold and latch, fed from the callouts' own minutes. `ReadingQueries` reads the ship once and gives it to `SituationWatch.Of` with the `armistice` signal. Its tests cover each situation, the order, none with no stream, the light's 60 seconds, the fuel's hold, latch and seat, a balance forgotten, and, as DATA-17 asks, that only the fixed words leave whatever the ship holds.
