# The Game's Readings as Views

The part of voice (`docs/voice.md`) on the game's readings the LLM reads as views: the hydrogen at this burn, and the player's and the ship's state with their bands.

What the game shows now reaches the LLM as three views `query` reads (`docs/voice-llm-views.md` "The Store's Query"): the hydrogen at this burn, from #178's item 11, and the player's and the ship's state, from #349. Each column is in `docs/crew-member-query.md` "The Views".

| View | Holds |
|---|---|
| `player_now` | The player's character now, one row: `health_share`, `oxygen_share`, `food_share` and `drink_share` to a whole percent, `body_temperature` in °C to one decimal place, and `heart_rate` in whole beats a minute, each with its band ("The Bands") in a column of its own (`health_band`); `breathable` (`yes` or `no`, the air where the player is); `outside_temperature` in whole °C; on 5.0 `crime_stat` as its level; and from `Game.log`'s moments, `crime_stat_raised_minutes`, `wound` (`bleeding` or `downed`) and `wound_minutes`, each null with none (the log's moments, below). No row with no stream |
| `ship_now` | The ship the player sits in, one row: `ship`; `power` and `shield_power` (`on`, `off`), `gear` (`down`, `up`, `moving`), `vtol` (`on`, `off`, `moving`) and `landed` (`yes`, `no`); `hydrogen_share` and `quantum_share` to a whole percent; `hydrogen_lasts`, the time the hydrogen lasts at the current burn ("under a minute", whole minutes up to 90, else hours to one decimal place) or the reason it can't be said ("not flying as pilot", "landed", "no reading at this burn"); `decoys` and `noise` as counts; `hull_share` and `shields_share` with their bands (5.0); and the count of warnings lit (`warning_count`). No row with no stream or no ship seated |
| `warnings_now` | Each warning lit: its system's word (`light`) and `minor` or `major` (`level`) |

- **The hydrogen's reading is the callouts'**: `CalloutFeed.Reading` (`docs/voice-callouts.md` "Hydrogen at This Burn"), the same `HydrogenEndurance` and the same `CurrentTrip`, read when the store is made fresh before a query rather than at a threshold, so that the view and the callouts never disagree.
- **No reading** comes, as for the callouts, when the burn is too slow to measure or the flight has just begun (fewer than two steps, or less than 60 seconds between them). `hydrogen_lasts` then holds "no reading at this burn", and `query`'s description asks the LLM to say that the burn is too slow to measure yet, not that the fuel is fine.
- **The rounding is the code's**, as every figure's (`docs/crew-member-query.md` "The Query").
- **The ship** is the one `CurrentTrip` names while the player is seated; seated elsewhere than the pilot's seat, `hydrogen_lasts` is "not flying as pilot", and the tank's share is `CurrentTrip`'s too.
- **The code**: `NowAdapter` in `App` writes `now.player`, `now.ship` and `now.warnings` from `NowReadings`, read on the dispatcher as the store is made fresh (`docs/crew-member-store.md` "The Tables"). `PlayerNow.From` reads the layer and the feed's last frame's time; `ShipNow.From` reads the layer, `CurrentTrip` and the same time. `ReadingQueries.Result` rounds each field by `Figures` and bands it by `StatusBands`, the same table the state note reads, so that a view and the note never disagree. The parts both share are in `Mags.Voice`: `StatusField`, a field's figure and band, made `unknown` with no value by `StatusField.Of`, and `StatusBands`, the bands' table with the warnings' words.

The player's and the ship's state (#349):

- **Two views, not one**, so that "how am I" and "how's my ship" each read a small row, and no ship seated never hides the player's state. A status report ("status report", "how are we doing") queries both.
- **Why they pass the test for a feature**: the HUD shows each field, but scattered over the visor, the ship's screens and the mobiGlas. Asked while both hands fly, one question gathers them, which saves the player the look away. They answer only when asked, so they mirror nothing unasked (`docs/voice-callouts.md` "What Is Not a Callout").
- **What each holds** is what a status question needs, and no more. Left out though the stream sends it: the speed, the altitudes, the heading and the boost, which the HUD shows where the eyes already are; the G-meter, the pressure, the gravity and the IFCS settings, which no question needs yet; the seat and the crew role, which `docs/voice-llm-allow-list.md` "The Allow-List" never sends, so `ship_now` reads alike in any seat; and the gimbals, the lights, the thrusters' and weapons' power and decoupled mode, whose fields are not yet confirmed to follow their toggles (#33). A field is added only with a question that needs it, and its row in `docs/voice-llm-allow-list.md` "The Allow-List".
- **`food` and `drink`** are the game's `hunger` and `thirst`, which fall as the character goes hungry or thirsty, so that a share is how fed they are. They are named for what the share means, so that "food 20%, low" can't be read the wrong way round.
- **The crime stat may reach the LLM**, on 5.0, as its level alone, in `player_now`: it is the character's standing under the game's law and names no one, and "am I wanted" is a question asked in flight. It leaves only in the result of a query that read it, and is kept nowhere but the store's table in memory, written again before each query, so that the ledger's rule of never keeping it holds (`docs/ledger.md` "What Is Never Kept").
- **The log's moments**, so that "am I wanted" and "am I hurt" have an answer on 4.10, whose stream sends no crime stat: `LogMomentsNow`, in `App` beside `ContractsNow`, holds when the crime stat last rose in this session, and the last `bleeding` or `downed` notice since the player last spawned, each by the time on its line. A join, a leave, a quit and the game's start or stop forget both, and a death or any spawn line forgets the wound, so that it is never held past a respawn, whether or not the respawn is recognised as one; a revive shows no line, so the wound is still held then. It takes every line of the running game, as `ContractsNow` does, so that a restart rebuilds it. `NowAdapter` writes the minutes since each into `now.player`, beside the vitals, so that they ride on the stream's row and leave only through `player_now` (DATA-23). They are held in memory only, never written to disk or to the app's log (DATA-5), and never kept in the ledger (`docs/ledger.md` "What Is Never Kept"). The log says neither when a wound ends nor whether its notice is a state or the game's hint, so `query`'s description says a wound was seen `wound_minutes` ago, never that it holds.
- **Read at the moment asked**, from the game-state layer and `CurrentTrip`, on the dispatcher, as the store is made fresh before each query (`docs/game.md` "The Game-State Layer"). The tables hold them in memory only, replaced at each query, and nothing of them is written to a file or the app's log.
- **The ship's figures**: the ship, the landing and the two fuels are `CurrentTrip`'s, so that the three views read one ship. A fuel is unknown until it has been above 0 since the player sat down, as the ledger's rule is (`docs/ledger-legs.md` "The Ship's Fuel"), so that 4.10's quantum fuel, never sent, is not said as an empty tank. `CurrentTrip` keeps whether each has been (`TripNow.HydrogenSeen`, `QuantumSeen`), and forgets it when the ship goes, as the recorder does.
- **A signal counts only when telemetry shows it**: a signal whose shown value comes from another source (`SignalValue.Source`), such as what the actions sent imply, is `unknown`, so that a guess is never said as the ship's state.
- **The warnings** are only those lit (`minor` or `major`), each by a word from a fixed table in the code, `StatusBands.WarningWords`: `pwr` power, `wpn` weapons, `thr` thrusters, `shld` shields, `cool` coolers, `qdrv` quantum drive, `radr` radar, `prox` proximity, `hit` hit, `misl` missile. With none lit, `warnings_now` has no row and `warning_count` is 0. A warning whose state is unknown makes `warning_count` null with `warning_band` `unknown`, so that no row is never said as all clear when a light was not read; the lights read lit are still rows. A gear or VTOL deploying or retracting is `moving`, since the player asks where it is, not which way it goes.
- **The figures are the code's**, rounded by `Figures` as every figure is (`docs/crew-member-query.md` "The Query"), so that the LLM can say each as given. A band is a word with no number in it.

## Unknown Is Not Well

A field the app can't read is said as not known, never taken as well.

- **No stream**, and so no row of `player_now` or `ship_now`: no game running, no telemetry stream, or no frame for 2 s. The stream sends about 17 frames a second (`docs/telemetry.md` "Status by Build"), so 2 s without one is a stall, not a quiet moment. The feed keeps the last frame's time (`docs/game.md` "The Game-State Layer", #351), since the layer holds a value unchanged while nothing moves and so can't show a stall itself.
- **No ship seated**, and so no row of `ship_now`: the player is on foot, or seated but before the ship's first frame, about 6 s after sitting down (`docs/telemetry-stream.md` "What the Stream Holds").
- **A field's band `unknown`**, with no figure: the layer holds no value for it, a signal is not telemetry's, the outside temperature reads -273.15, a fuel has not been above 0 since the player sat down, or the build has no such field, as 4.10 has no `hull`, `shields` or `crime_stat`. It is in the row rather than left out, so that a question about the shields on 4.10 is answered as not known rather than read as nothing wrong.
- **`query`'s description says so**: a band of `unknown` is not known, never fine; a figure with no band is said as itself, never judged high or low; and no row means nothing can be read now.

## A Reading Whose Sign Matters

No fuel figure is to reach the LLM below 0. Where a sign would carry the meaning, the code says it in a word of its own and gives the figure as a positive one beside it, so that the model never has to read a minus sign to get the answer right.

- **Why**: nothing checks an answer's figures in the app (`docs/voice-llm-checking.md` "Checking the Answer"), so "12% left" could be spoken where the reading was -12%, a tank that would run dry (#253). The model reads a word it is given more reliably than it keeps a sign it must copy, and the word is the answer to "will I make it".
- **`trip_fuel`, on each fuel's row**:
  - **The tank runs dry** where what would be left is below 0, as the callouts' trip check has it; left at exactly 0 holds fuel.
  - **`enough`**, a word the code works out from the unrounded figures, as the callouts' trip check does (`docs/voice-callouts.md` "Fuel for the Trip"): `yes` when the tank would still hold fuel after the leg that used the most; `tight` when it would run dry only after that leg, or when there is no usual (fewer than three legs) and the most would run it dry; `no` when the usual leg would run it dry. Null on the row with no fuel, beside the `reason`.
  - **`left_after_usual_share` and `left_after_most_share`** are never below 0%: null where the tank would run dry. They round as every share does, so that a tank left with under half a percent reads 0% beside `yes` or `tight`, and the word, not the figure, says whether the fuel lasts.
  - **`short_after_usual_share` and `short_after_most_share`** take their place there: how much the tank lacks, as a positive share, rounded up to at least 1%, so that a tank that runs dry is never "short by 0%". Null where the tank would hold fuel. So of each pair, `left_after_` and `short_after_`, one holds a figure, or neither with no reading.
  - **`query`'s description** asks the LLM to answer "will I make it" from `enough`, and to give a figure only as the column names it: what is left, or what it would be short by.
- **A leg's fuel used** is never below 0% in `legs` and `routes`, nor the usual and the most in `trip_fuel` (`usual_share`, `most_share`): a fuel that rose by less than 0.02 over a leg leaves the leg in the figures (`docs/ledger-legs.md` "What Spoils a Leg"), and is given as 0% used, since the rise is the reading's noise and not fuel gained. What would be left is worked out from the usual and the most as given, so that it is never more than is in the tank. A spoiled leg whose fuel rose, as on a refill on the way, has no figure, since 0% would say it took none.
- **The other fuel figures can't be below 0**: a share in the tank (`now`, `ship_now`) is the game's reading from 0 to 1, and `hydrogen_lasts` is words or a time.
- **The ledger keeps its signs**: `UsualFuel` and the callouts' `TripKind` stay signed, since only the code reads them. The change is in what `NowAdapter` writes to `now.trip_fuel` and in the views.
- **Money** is not a reading, but the views give it the same rule ("A Money Figure's Sign").

### A Money Figure's Sign

Decided for #522 (`docs/crew-member-query.md` "The Views"). No money figure a view gives is below 0.

- **A figure and a word**: each money figure a view gives that can be below 0 is given as a positive one, with a word beside it that says which way it went, worked out by the code from the unrounded figure: `profit`, `loss` or `even` at exactly 0. The adapter writes the word into the table as a plain column, since a word a view worked out would be a computed text column, which `query` refuses. `Outcomes` (`Mags.Store.Queries`) holds the words and works them out, and `HistoryAdapter` and `ContractsAdapter` write each figure through it as its absolute value.
  - **`runs`**: `profit_auec` and `rate_per_hour`, with `outcome`, one word for both, since a rate has its profit's sign.
  - **`ship_months`**: `profit_auec` with `outcome`, and `profit_after_running_costs_auec` with `outcome_after_running_costs`.
  - **`contracts`** (the universe's): `gives_reputation` with `reputation_outcome`, `gain`, `loss` or `none`, null where the amount is calculated.
- **Over several rows**: a sum or a pooled rate of positive figures would add a loss as a profit. So the aggregates take the figure and its word: `pooled_rate(profit_auec, outcome, hours)` gives the pooled rate as a positive figure, `net_auec(profit_auec, outcome)` the net profit as one, and `net_outcome(profit_auec, outcome)` the word for both. `query`'s description asks for these over a profit, never `sum` or `avg`, and for the word to be said with each figure.
  - **How they add up**: each takes a row's profit as negative where its word is `loss`, and leaves out a row with any argument null; with no row left, each gives null, as `pooled_rate` does with no hours. A word other than `profit`, `loss` or `even` fails the query (`QueryConnection.OutcomeMisused`), so that a profit is never netted with another column's word, and the model reads the error and writes the query again.
  - **A rank**: a positive figure ranks a big loss as a big profit, so the description asks for a rank as `CASE` on the word, the figure made negative for a loss, over the view's columns or the aggregate calls themselves. An alias won't do: inside an expression in `ORDER BY`, SQLite reads a name as the view's column before the select's alias, so a rank by `outcome` would take one row's word, not the group's.
  - **`net_outcome`'s word** is a computed text column, which `query` would refuse. A column that is one bare call of it passes, as one of `place_named` does (`docs/crew-member-query.md` "The Query"), and the result reads it as a word, not a figure (`QueryViews.WordFunctions`).
  - **The group's word, never each row's**: the result gives `net_outcome`'s word with "overall" after it, "profit overall", so that a group with a run that lost money is never spoken as all profit (#551). Only the result says it: inside the query the word stays bare, so that a rank's `CASE` on `'loss'` still holds, and a view's own `outcome`, each row's, leaves as it is. A query that writes the word as the result reads it, `'loss overall'`, is refused with the bare word to write, since it would match nothing and a rank would take a loss as a profit with no error.
- **What stays as it is**: running costs, what is spent and kept apart, a claim's fee and a price are positive already; the ledger and the console report keep their signs, since only the code reads them.

## The Bands

Each field's bands, and their thresholds, are one table in the code, `StatusBands`, each field's `FieldBands` holding its words and thresholds in the unit the layer holds the reading in (a share as a fraction), so that a threshold is set in one place. A band is worked out from the unrounded reading. A threshold comes from a recorded session, never a guess. Where the game warns on the HUD, the band starts at the reading at its first warning, so that Mags calls "low" what the game calls low; where it doesn't warn, at the edge of what calm play showed. A field whose threshold no recording has set yet is sent with its figure and no band.

| Field | Bands | Threshold | Set from |
|---|---|---|---|
| `health`, `oxygen`, `food`, `drink` | `low`, `normal` | `low` below the reading at the HUD's first warning | #353's session, set in #356; no band until then |
| `body_temperature` | `cold`, `normal`, `hot` | beyond the readings at the HUD's cold and hot warnings | #353's session, set in #356; no band until then |
| `heart_rate` | `normal`, `high` | `high` above 113 bpm, the most seen on LIVE (`docs/telemetry-stream.md` "What the Stream Holds") | LIVE; checked against #353's calm play in #356 |
| `breathable` | `yes`, `no` | the game's flag | the stream |
| `outside_temperature` | none | the figure alone, since what is too hot or cold depends on the suit, which the stream does not name | — |
| `crime_stat`, 5.0 | none | the level is its own scale | — |
| `power`, `shield_power` | `on`, `off` | the game's flags | the stream |
| `gear` | `down`, `up`, `moving` | the game's states | the stream |
| `vtol` | `on`, `off`, `moving` | the game's states | the stream |
| `landed` | `yes`, `no` | the game's flag | the stream |
| a warning | `minor`, `major` | the game's states (`docs/telemetry-signals.md` "Signals") | the stream |
| `hydrogen`, `quantum` | none | the figure alone; `hydrogen_lasts` says how long the hydrogen lasts | — |
| `decoys`, `noise` | none | the count alone | — |
| `hull`, `shields`, 5.0 | `low`, `normal` | `low` below the reading at the HUD's first warning | a 5.0 session, in #357; no band until then |

- **Every field also has `unknown`** ("Unknown Is Not Well").
- **The recording** (#353) is made with a capture, which keeps the vitals (`docs/telemetry-recording.md` "Recording a Session"), and the design reads only its summary and notes, never the capture (`docs/telemetry-recording.md` "Summarising a Session").
- **A threshold the recording can't settle**, such as a warning that never showed, leaves the field with no band, and is filed.

## The Crew Member's Word for It

- **In the world**: the player's state is read off their suit, and the ship's off its board ("the shields light is lit on the board"); `unknown` is a reading Mags can't get, and no row that the suit and the board aren't reading through to her. Neither names the stream, the game or a tool (`docs/voice-llm.md` "The Crew Member").
- **Only what was asked**: an answer gives the fields the question asked for, or for a status report what is not `normal`, `unknown` included, then that the rest reads normal, so that a report stays within three sentences. A field with no band is given as its figure when asked for, and is not called fine or not.
- **No advice the HUD already gives**: Mags says the state, not what to do about it ("food's low", never "you should eat"), since the game shows both.
- **Never a callout**: what these views hold is said only in the answer to a question whose query read them. No rule speaks it unasked, and a band crossing a threshold plays nothing (`docs/voice-callouts.md` "What Is Not a Callout").

## A Status Report Offline

A status report is not a fixed phrase, and is not answered on the PC without the LLM. Offline, "how's my ship" is a question like any other, and the player hears "No key for answers." or "No answer came." (`docs/voice-llm.md` "Offline").

- **Why**: the fixed phrases are actions for the moments both hands fly (`docs/voice-commands.md` "The Fixed Phrases"), and a status is a question; offline, the HUD still shows every field, so the player loses only the gathering of them, not the state. An answer worded on the PC would be a second wording of the state to keep in step with the views, and a phrase matched word for word would miss most of the ways a status is asked.
- **Revisited** from real play: should the player ask for a status in a fight often enough that the round trip costs them, an app's own phrase ("status") with a fixed wording built from the bands is the change, with its own row in `docs/voice-callouts.md` "The App's Own Phrases".

## The Measure

The measure set (`docs/voice-llm-models.md` "The Models") holds "how's my ship", whose answer gives the hydrogen at this burn as well, "will I make it", and "give me a status report", which needs both `player_now` and `warnings_now`, and so asks the player's state too. The made-up readings for them are invented, with one field low, one `unknown` and one warning lit, so that the run shows each said as designed. The made-up player (`MadeUpWorld`) has food `low`, which it sets itself since no threshold is set before #356, the crime stat `unknown` as on 4.10, the air not breathable, and the rest with their figures and no band. Its log's moments (`MadeUpStore`) are the crime stat raised 25 minutes ago and the player seen `downed` 12 minutes ago, by the store's clock, so that the log's set (#554) measures a wound said as seen then, never as one that holds. The made-up ship is a Cutlass Black in flight, its hydrogen lasting 23 minutes at this burn, with the shields' light lit at `major` and the coolers' at `minor`, the quantum fuel `unknown` as on 4.10, and the hull and shields `unknown` as before 5.0.
