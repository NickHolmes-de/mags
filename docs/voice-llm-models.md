# The Models

The part of voice (`docs/voice.md`) on the models: one per job, and how `measure-llm` measures them. A run's figures stay in its issue; this document keeps the current baseline only ("The Baseline").

## The Model for Each Job

One constant per job in `LlmModels`, so that measuring changes it in one place (ADR 0012):

- **An exchange**, command or question: **Claude Haiku 5.5 with thinking off**, the fastest, since the player waits on it, and the first request must pick a command or a query from the player's words alone. Adaptive thinking at `low` effort gained nothing the spread between runs doesn't cover and cost about a third of a second before every answer (#200, #266). On the rewritten prompts, neither thinking nor Claude Sonnet 5.5 gained anything either, while Sonnet 5.5 was over a second later to the first sentence and its worst hour twenty times Haiku 5.5's (#654). Typed questions keep the spoken ones' setting. A larger model is worth measuring again when a line that matters fails on Haiku 5.5 across runs and passes on Sonnet 5.5.
- **A question's later rounds** stay on Haiku 5.5 unless measuring shows it picking the wrong queries or wording the figures wrongly; then the rounds after the first move to Claude Sonnet 5.5, and the worst hour is the second row of the table in `docs/voice-llm-checking.md` "The Cost of the Worst Hour".
- **A debrief**: Claude Sonnet 5.5, as ADR 0012 suggests, since no one waits on it mid-flight (`docs/voice-debriefs.md` "The Debriefs").

## The Sets

Made-up utterances, kept with the tests as text fed past the speech-to-text, none a clip of a voice (DEV-12). Each set is a file of its own, run on its own, so that each stays within the hourly bound and its runs stay comparable. A test reads each and checks its shape; for every line marked `query` it runs a fixed query over the made-up store and finds what the line `expects` there, so that a miss is the model's (#423).

- **The main set**, `tests/Mags.Tests/Voice/llm-measure-set.txt`, 60 lines, guards the commands and the ledger's questions:
  - **20 commands**, short as a player says them ("wheels down", "pop flares", "call the tower"), none a fixed phrase or a variant, since those are matched on the PC and never reach the LLM (`docs/voice-commands.md` "Matching"). Every action is covered but the three toggles, which players don't say, and four lines are two actions at once (#434). The doors are "pop the doors open" and eject is "eject me from the ship", phrasings that can only mean them, since "open her up" and "get me out of here" may as well mean the throttle or a jump, and got no action, which is the safe reading, so `game_action`'s description gets no hint for either (#268, #324).
  - **40 questions**, each marked `query`, `none` or `self`: the ledger's, two of them testing a least count; the hydrogen at this burn, the ship's and the player's state; places; four grouping or filtering by two things at once (#396); two answered by a count or a total (#258); six joining two things in one query or a chain (#203); and three needing no tool, answered with no list.
  - **4 lines with a made-up state note**, one a question it does not bear on (`docs/voice-llm-briefing.md` "The State Note"), and **4 with a made-up situation**, each answered within its sentences (`MeasuredUtterance.MostSentences`, `docs/crew-member-speech.md` "The Tone From the Situation").
  - **3 follow-ups**, each marked `follow-up` and sent with the words of the line before when that one ended in an answer, as the app sends them (DATA-31, `docs/voice-llm.md` "One Exchange"); one is the command "pop flares" under fire, which must still be carried out, since only the player's words are carried (GAME-16, #653).
  - It stays at 60: a task that adds a line drops a doubled one, so that every action stays covered.
- **The universe's set**, `tests/Mags.Tests/Voice/llm-universe-set.txt`, 14 questions of the scenarios Ship Stats, A Better Power Plant, Crafting a Power Plant, A Promotion and Where to Mine (`docs/crew-member.md` "The Scenarios"), over the made-up universe (#485). Its names are said as a player says them ("Super Hornet", "Senior Contractor", "Quantanium"), so that matching with `LIKE` is measured. What is not known, such as a power plant's heat, is read with `--answers`.
- **The log's set**, `tests/Mags.Tests/Voice/llm-log-set.txt`, 16 questions over what the game's log adds to the store: earnings by faction and difficulty, the contracts held now, losses, purchases, and the log's moments in `player_now` (#543, #554). Its factions are said as a player says them ("InterSec", "the bounty hunters"). What a line can't check, such as a loss's cost said as at least, is read with `--answers` (#551).
- **The character's set**, `tests/Mags.Tests/Voice/llm-character-set.txt`, 11 questions from the kinds of failure #651's review found in play: what it guards is `docs/crew-member-speech.md` "What the Character's Set Guards". A question about Mags himself is marked `self` and answered in up to three sentences; a story of his past is marked `story` and answered in up to eight.

**`measure-llm` guards the function half only** (`docs/crew-member-character.md` "Why It Is Needed"): the commands, the queries, the number check and the lines with `expects`. A change of the persona must keep those within the spread of #654's runs in "The Baseline", the function half before the character, which the prompts were tuned to win back (#679, #680). Whether Mags is worth having aboard, his voice, his dialect and his swearing are judged in play (`docs/crew-member-character.md` "How He Is Judged").

## Running the Measure

`mags voice measure-llm --set <file> [--thinking off|low] [--model haiku|sonnet] [--answers]` (`LlmMeasure`), run by the developer against the real API with the player's key, never by the tests, so that the tests call no service (T24):

- **Each utterance runs through `Answers`**, as the background app does, offering `query`, `ship_build` and `game_action`, against a made-up world (`MadeUpWorld`) that gives the line's state note and situation, so that no player's data is sent. The briefing's place and ship come from the made-up store as the app's come from its own: the player at Everus Harbor, which has a made-up entry on the charts, in the Cutlass (`docs/voice-llm-briefing.md` "Where and the Ship"). `query` runs over a made-up crew member's store (`MadeUpStore`): the app's own tables, views and places' functions, with invented runs, legs, contracts, purchases, readings, a made-up universe and a few made-up places, written by the app's own `PlacesAdapter`. It has a refinery away from the player, so that "when was I last at the nearest refinery" has a place other than where the player is (#275, #277). Its dates are set from the clock, so that the model sees no month that disagrees with today's date (#326).
- **`--thinking low`** sends adaptive thinking at `low` effort (`LlmThinking.AdaptiveLow`); off, the default, sends the requests as the app does. With thinking on, a response's `thinking` blocks are sent back unchanged with the tool results, as the API asks; they hold nothing from the PC, and the log never names them.
- **`--model sonnet`** sends every request to Claude Sonnet 5.5 rather than Haiku 5.5, so that a larger model can be compared on the same set (#654). Thinking off is `disabled` on Haiku 5.5 and `between_tools` on Sonnet 5.5, which refuses `disabled` (`LlmModels.ThinkingOff`). The app's own model, `LlmModels.Exchange`, does not change.
- **`--answers`** prints each answer as spoken below its line, so that what a line can't check is read.
- **Its exchanges count against the hourly bound**, so a set holds at most 60. A run costs a few cents on Haiku 5.5, and a dollar or two on Sonnet 5.5.
- **The output** is a line per utterance and two summary lines, in the form `LlmMeasure` writes them, printed to the console and kept in no file, since its ledger and utterances are made up (DATA-19, #270). The rounds and how an exchange ended are what `Answers.AskAsync` returns (`ExchangeEnding`), not a search of the log, so that a change of the log's wording can't break the measure. An answer with no sentence spoken shows as "no answer", never as a failed check (#274).

## What Is Counted

`LlmMeasure` holds each count and the words it looks for:

- **Commands** given exactly the right actions; **questions** that called each tool their line names, and none where they need no tool. A call of a tool that has left is refused as no such tool, and its line is wrong.
- **The number check** on every answer (`AnswerCheck`, `docs/voice-llm-checking.md` "Checking the Answer"), with each failing number as written, its kind and its sentence, so that the reading of a failed number is seen rather than guessed (#322).
- **The world**: an answer holding a word of `OutOfWorldWords`, printed with its sentence, so that a word said in the world ("repair tools") is told from one that breaks it (`docs/voice-llm.md` "The Crew Member").
- **Lists**: a phrase of `ListWords` in any answer, or three or more commas in a sentence of an answer needing no tool but one about Mags himself. The commas count only there, since an answer from a tool may rightly string its facts in clauses (#403), and the phrases are narrow, so that an in-character line that lists nothing is not counted (#661).
- **Recall**: a phrase of `RecallWords` where no earlier words were sent, and of `AnswerRecallWords` where they were, since Mags may refer back to what the player asked but not to what he answered (`docs/crew-member-speech.md` "Memory").
- **A speaker's label** and **reasoning** an answer opened with, read in the text as the model wrote it, since the app takes the one off and holds the other back (`SpeakerLabel`, `Reasoning`, `docs/voice-llm.md` "The Crew Member"); each sentence held back is printed.
- **The state note** left out of an unrelated answer; **the questions needing no tool** that called none, within their sentences; **the answers with a situation or a major item** within the sentences it allows; **the follow-ups** sent with the words before them.
- **`expects`**: a line's last column, groups joined by `;`, each met by any of its alternatives joined by `/`, as whole words in any case, which the answer must hold. Every line marked `query` must have one, or the run does not start. A line with `expects` is answered right when it holds them, passes the number check and called the tools it names.
- **`allows`**: a column before `expects`, words joined by `;` that the number check takes as held, for a name Mags brings from lore that holds a number word: "what do you make of the Nine Tails" has `allows Nine Tails` (#661).
- **The queries**: each printed below its line, with its run time, any refusal, and what the guards can't see in it (`StoreQueryTool.Unguarded`, `docs/crew-member-query.md` "The Query"): "arithmetic on a number it wrote" or "an average of rates". It reads the text, not the query's meaning, so it errs towards naming.
- **The times and tokens**: the median time from the text to the actions and to the first sentence, the first request's median input tokens, and the median output tokens of a request that called a tool.

## The Baseline

The runs a persona change is measured against: the main set on Claude Haiku 5.5 with thinking off, #654's two runs of the prompts #652 to #666 built beside #669's two runs of the character, with the prompts #680 tuned and the briefing of the moment (`docs/voice-llm-briefing.md`). Each new baseline replaces this table; it is never added to.

| | #654, two runs | #669, two runs |
|---|---|---|
| Commands given the right actions | 20 and 20 of 20 | 20 and 20 of 20 |
| Questions given the right queries | 40 and 39 of 40 | 39 and 39 of 40 |
| Answers passing the number check | 40 and 40 of 40 | 40 and 38 of 40 |
| Answers in the world, recalling nothing, with no speaker's label | 40 and 40 of 40 | 38 and 39 of 40 |
| Unrelated answers leaving the state out | 1 and 1 of 1 | 1 and 0 of 1 |
| Answers with no list | 40 and 39 of 40 | 39 and 39 of 40 |
| Answers the model opened with no reasoning | 40 and 40 of 40 | 40 and 40 of 40 |
| Questions needing no tool, short and with no tool | 2 and 2 of 3 | 2 and 2 of 3 |
| Answers within the sentences their situation or note allows | 3 and 4 of 5 | 4 and 4 of 5 |
| Lines with `expects` answered right | 35 and 37 of 37 | 35 and 34 of 37 |
| Queries refused | 4 of 72 and 7 of 75 | 2 of 63 and 2 of 63 |
| Median input tokens of the first request | 7,129 | 8,891 |
| Median time to the actions | 1,271 and 1,189 ms | 932 and 942 ms |
| Median time to the first sentence | 2,852 and 2,974 ms | 2,300 and 2,464 ms |
| Follow-ups sent with the words before them | 3 and 3 of 3 | 3 and 3 of 3 |

The first request carries about 1,760 tokens more than #654's: the character's persona about 1,610, and the briefing and its sentence about 150. The first sentence still comes about half a second sooner than in #654's runs, as it did in #680's three runs of the character before the briefing (2,298 to 2,321 ms), so its tokens cost no time a run can see. The made-up store is read with no write of `now`, so the app's own write before the briefing is not in these times; it is bounded at 250 ms (`docs/voice-llm-briefing.md` "Where and the Ship"). The prompts are within #654's spread on the commands, the queries and the follow-ups. Outside it, by a line or two a run:

- **The number check**: a count said in words of rows the model counted itself ("a run or two with no faction") and an ordinal ("the one I'd look at first"). Each is a kind the prompt names already (`CountSentence`), so naming it again moves nothing.
- **The world and the label**: a speaker's label the model opened with ("Mags here."), which the app takes off (`docs/voice-llm.md` "The Crew Member"), and "patch" said in the world ("get someone to patch you").
- **The state left out**: one run's answer to the unrelated question named the high heart rate as advice, as one of #389's runs did (#404).
- **The lines with `expects`**: "what else is on the moon I earn most at" takes Hurston, a planet, for the body and misses Miller's Rest, a query's miss; and an answer that opens with its figure says it in words ("Twenty-three minutes", "Two thousand six hundred auec"), though the hard rules ask for digits even at a sentence's start.
- **Lists and reasoning**: "what's the best ship in the verse" queries the ships and strings them in clauses, as the character's runs have from the start.
- **The situation**: "how's my ship" and "will I make it" under fire run to two sentences or three in some runs, despite the register's example (`docs/crew-member-speech.md` "The Tone From the Situation").
