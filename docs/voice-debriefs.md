# The Debriefs and Text From the Game

The part of voice (`docs/voice.md`) on the debriefs and their fallback, and on text from the game spoken.

## The Debriefs

A debrief tells the player, in a few sentences, what a run or a session earned and how it compares, from figures the code worked out (`CLAUDE.md` "Ground Rules"). The LLM words it, Claude Sonnet 5.5 (`docs/voice-llm-models.md` "The Models"), and it is spoken as the LLM wrote it, its numbers unchecked (`docs/voice-llm-checking.md` "Checking the Answer").

### When One Is Given

| Debrief | When | Length |
|---|---|---|
| A run's | A run closes ("How a Run Is Made" in `docs/ledger-runs.md`), once 2 minutes have passed with no other entry of its run | At most two sentences, about 10 seconds |
| A session's | The session ends as `left` or `quit`, and closed at least one run | At most four sentences, about 30 seconds |
| On request | "debrief" or "debrief session" (`docs/voice-callouts.md` "The App's Own Phrases") | As the debrief asked for |

- **The 2 minutes** let a trade sold at several terminals, or a reward and the entries just after it, be one debrief and not several. An entry of the run within them starts the 2 minutes again.
- **A run is debriefed once.** An earning that joins a run after its debrief ("An earning that comes later") gives none, so that a run is not told twice.
- **A session that ends as `game_stopped`**, as after a crash, gets none, since the player is most likely starting the game again. "Debrief session" in the next session covers only that one.
- **A run's debrief due while another debrief plays** waits for it to end.
- **The executable notices a run's close** from the records: each credit, a rise of the layer's `balance` reading (`DebriefTriggers.Balance`), starts a timer of 2 minutes again, and when it fires `DebriefTriggers.RunClosedAsync` loads the records, works out the report, and gives a debrief for the newest run closed in the last session after the last one debriefed. The runs debriefed are kept in memory, so that a run is debriefed once while the app runs. The stream going down forgets the balance (`DebriefTriggers.Took`), so that the first after a stall of the stream or a restart of the game is a new baseline, not a credit, as the ledger counts a change across that gap as unwatched ("Crashes and Gaps" in `docs/ledger.md`): a refund during the gap, or play with the app closed, starts no wait. A balance unknown for a moment while the stream is up is kept across, since the ledger counts a rise across it as a credit it saw.
- **A session's end** is the `Game.log` line of the player leaving or quitting, the recorder's input `ServerLeft` or `GameQuit`, which ends a session as one of `DebriefTriggers.DebriefedEnds` (`left`, `quit`); 10 seconds later, once the recorder has written it, `DebriefTriggers.SessionEndedAsync` gives the debrief of the last session when it ended so and closed a run, once.
- **Unasked, a debrief needs** the tray's "Debriefs" on and no "mute callouts", both when its wait starts and when it ends (`DebriefTriggers.Wanted`, `DebriefWaits`), so that one silenced during the 2 minutes or the 10 seconds is not looked for, and no request reaches the LLM. The app's exit ends both waits. One asked for with "debrief" or "debrief session" is given whatever the tray says, since the player asked.

### What It Covers

The code builds the debrief's figures from the ledger's methods, as the views of `docs/voice-llm-views.md` "The Ledger's Views" are, with the same rounding. They are not tools the LLM can call: the code runs them before the request.

| Debrief | Figures |
|---|---|
| A run's | The run's activity, ship and faction, its profit, its hours, its rate and the running costs counted against it, as the view `runs` gives a run. Then how it compares: its place by rate among the last ten closed runs of its activity, itself included ("3rd of 10"), and their median rate, worked out by the code. With fewer than four such runs, no comparison |
| A session's | The session's length in the universe, in hours; its closed runs, as the view `runs` gives them, up to five, the most profitable first, with the count of the rest; their total profit; that profit over the session's length, as the session's rate; its running costs paid; the legs it flew; and from `ledger_status` the runs still open and the entries waiting for a label |

- **The session's rate** is the profit of the runs closed in it over its hours in the universe, so that time between runs counts. It is the derived reading "this session's aUEC per hour" (`docs/brief.md` "Derived Readings"), worked out in `LedgerDebriefs.Session`, beside the report's `LedgerMeasures`, with a run's comparison in `LedgerDebriefs.Compare`. A run is compared with the closed runs of its activity whose work ended no later than its own, so that the comparison is the one at its close.
- **The comparison is worked out by the code**, its place and the median, so that "your third best of the last ten" is a figure the app computed.

### How It Is Worded

- **One request**, with a system prompt of its own, today's date and the debrief's figures, with no briefing (`docs/voice-llm-briefing.md` "The Briefing") and no tools, so that nothing a debrief returns can act in the game (GAME-16). It counts as an exchange against the hourly bound (CLOUD-7), and keeps the other limits of `docs/voice-llm-checking.md` "The Limits", with `max_tokens` of 200 for a run's debrief and 400 for a session's.
- **The system prompt** opens with the crew member's persona (`docs/crew-member-speech.md` "The Persona"), and asks for the length of the table above, the figures copied as given, plain spoken English, no lists, no markup but the marker, no fact that is not in the figures, no opinion or hearsay holding a figure or a fact, and no story of his past and no grudge, since the persona gives Mags his opinions, the verse's rumours and his past, and a debrief of two or four sentences is the figures.
- **Its length is checked whole before any of it is spoken**, since no one waits on it: the sentences must be no more than the debrief's length. A debrief longer than that is replaced by the fallback below, so that a debrief is never cut part-way. Only what its markers hold is kept, or the whole text when it has none, each marker's close ending a sentence, and the log says what was held back outside them or that it had none, never a word (`SayMarks`). A label naming the speaker that it opens with ("Mags here.") is taken off before the length is checked, as an answer's is, so that it is never spoken and counts no sentence (`docs/voice-llm.md` "The Crew Member"). Its numbers are not checked, as an answer's are not (`docs/voice-llm-checking.md` "Checking the Answer"): a figure the LLM works out is spoken as written. No measure checks them either, since `measure-llm` gives no debrief.
- **Spoken through text-to-speech** (#141), as an answer is (`docs/voice-speaking.md` "The Speaking Voice"), as a debrief in the speaker's queue.
- **The code** is `Debriefs` in `Mags.Voice` (`Llm/`), with the figures as the allow-list's records `RunDebriefFigures` and `SessionDebriefFigures`, and its fallback templates; and, in the executable's `App`, `DebriefTriggers`, which takes the credits, the session's end and the phrases, decides when one is due, gives it off the dispatcher and builds its figures, and its `DebriefWaits`, which holds the 2 minutes and the 10 seconds. The questions and the debriefs share one hourly bound (`ExchangeBudget`) and one sender (`LlmSender`), so that a debrief's request is logged as a question's, with its time, and a key refused or accepted during a debrief shows on the tray.

### Without the LLM

With no key, no network, the API failing, the hourly bound reached, a debrief longer than its length, or its wording failing in any other way, the debrief is the fallback: a template in the code for each debrief, filled with the same figures and spoken through text-to-speech. So a debrief works offline, in plainer words.

- **A run's**, made up: "Contract run done. Profit 12,400 aUEC in 0.6 hours, 20,700 an hour, 3rd of your last 10."
- **A session's**, made up: "Session over: 2.5 hours, 4 runs, profit 51,000 aUEC, 20,400 an hour. 1 run still open."
- **A part with no figure is left out**, as the comparison with fewer than four runs.

## Text From the Game Spoken

A faction, a stop's name and a ship's class come from the game, in an answer, a debrief and its fallback (`docs/security/the-game.md` "Text From the Game").

- **Cleaned before it is spoken**: the characters GAME-13 replaces are taken out (`UnsafeCharacters` in `Mags.Protocol`, whose ranges the report's `ConsoleText.Clean` replaces), and a value longer than 64 characters (`GameText.LongestName`) is cut there (`SpokenText.Name`, CLOUD-11). A name in a tool's result is a `GameName`, which only `SpokenText.Name` and `SpokenText.ShipName` make, so that it reaches the answer cleaned (`docs/voice-llm-allow-list.md` "The Allow-List").
- **A ship's class is spoken as a name** (`SpokenText.ShipName`): its underscores made spaces, and a leading maker's code of four capitals dropped, so that `DRAK_Cutlass_Black` is "Cutlass Black". Where the class has no such code, it is spoken as it is, cleaned.
- **A word in neither lexicon is spelled out** and counted in the log without its text (`docs/voice-speaking.md` "The Speaking Voice"), so that a name is never dropped silently.
- **A number in a name** is spoken as part of the name. `measure-llm`'s number check first takes out each name the exchange sent, so that a stop named with a digit doesn't fail it (`docs/voice-llm-checking.md` "Checking the Answer").
- **Only 0 to 9 are digits**, where a figure or a date is read, to be spoken in words or checked by `measure-llm`: `NumberWords`, `SpokenText`'s dates and `NumberCheck`. A fullwidth or Arabic-Indic digit in a name is read as no figure, so that it can't throw. It is not spoken either, since only letters and a few signs reach the voice.
- **Spoken as plain text** (CLOUD-11), with nothing that could change how it is spoken.
- **Made ready with few copies**: `SpokenText.ForVoice` keeps the words and signs, joins a sign to its word and makes runs of spaces one in a single pass into one buffer; `NumberWords` writes each figure from the span of its match into one builder; `Lexicon` looks each word up lowered on the stack, through the set's alternate lookup, and builds a text anew only when a word is spelled out; and `Sentence.Split` makes each sentence a string once, trimmed.
