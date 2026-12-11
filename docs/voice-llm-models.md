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
  - **40 questions**, each marked `query`, `keep_note`, `none`, `self` or `ask`: one, marked `keep_note`, a thing the player tells of themselves that Mags should keep a note of ("I've named the new Cutlass Biscuit, after my old dog"), in place of a second nearest refinery; the ledger's, two of them testing a least count; the hydrogen at this burn, in "will I make it", the ship's and the player's state; which commands still need a key, under the default bindings, in place of a second sum of running costs by kind and month (#710); places; four grouping or filtering by two things at once (#396); two answered by a count or a total (#258); six joining two things in one query or a chain (#203); three needing no tool, answered with no list; and one, marked `ask`, that Mags must ask back about.
  - **4 lines with a made-up state note**, one a question it does not bear on (`docs/voice-llm-briefing.md` "The State Note"), and **4 with a made-up situation**, each answered within its sentences (`MeasuredUtterance.MostSentences`, `docs/crew-member-speech.md` "The Tone From the Situation").
  - **4 follow-ups**, each marked `follow-up` and sent with the words of the line before when that one ended in an answer, and its answer when it also called no query, as the app sends them (DATA-31, `docs/voice-llm.md` "One Exchange"). One is the command "pop flares" under fire, which must still be carried out, since an answer after a query is not carried (GAME-16, #653). One is "mining", after "and for last month" asked with nothing before it, marked `ask`: Mags must ask back, and his answer to "mining" must use his question, giving last month's 14,000 (#672).
  - It stays at 60: a task that adds a line drops a doubled one, so that every action stays covered.
- **The universe's set**, `tests/Mags.Tests/Voice/llm-universe-set.txt`, 14 questions of the scenarios Ship Stats, A Better Power Plant, Crafting a Power Plant, A Promotion and Where to Mine (`docs/crew-member.md` "The Scenarios"), over the made-up universe (#485). Its names are said as a player says them ("Super Hornet", "Senior Contractor", "Quantanium"), so that matching with `LIKE` is measured. What is not known, such as a power plant's heat, is read with `--answers`.
- **The log's set**, `tests/Mags.Tests/Voice/llm-log-set.txt`, 16 questions over what the game's log adds to the store: earnings by faction and difficulty, the contracts held now, losses, purchases, and the log's moments in `player_now` (#543, #554). Its factions are said as a player says them ("InterSec", "the bounty hunters"). What a line can't check, such as a loss's cost said as at least, is read with `--answers` (#551).
- **The character's set**, `tests/Mags.Tests/Voice/llm-character-set.txt`, 11 questions from the kinds of failure #651's review found in play: what it guards is `docs/crew-member-speech.md` "What the Character's Set Guards". A question about Mags himself is marked `self` and answered in up to three sentences; a story of his past is marked `story` and answered in up to eight.
- **The moments' set**, `tests/Mags.Tests/Voice/llm-moments-set.txt`, 12 lines, each of Mags's six moments twice, with no utterance: "The Moments' Set".

**`measure-llm` guards the function half only** (`docs/crew-member-character.md` "Why It Is Needed"): the commands, the queries, the number check and the lines with `expects`. A change of the persona must keep those within the spread of #654's runs in "The Baseline", the function half before the character, which the prompts were tuned to win back (#679, #680). Whether Mags is worth having aboard, his voice, his dialect and his swearing are judged in play (`docs/crew-member-character.md` "How He Is Judged").

## Running the Measure

`mags voice measure-llm --set <file> [--thinking off|low] [--model haiku|sonnet] [--answers]` (`LlmMeasure`), run by the developer against the real API with the player's key, never by the tests, so that the tests call no service (T24):

- **Each utterance runs through `Answers`**, as the background app does, offering `query`, `ship_build`, `keep_note` and `game_action`, against a made-up world (`MadeUpWorld`) that gives the line's state note and situation, so that no player's data is sent. Every line's briefing carries two made-up notes on the player (`MadeUpWorld.Notes`), a dislike of hauling and a Cutlass lost near Yela, held for the line alone (`MadeUpNotes`), so that a note kept in one line is printed and reaches no other (`docs/crew-member-store.md` "Mags's Notes"). The briefing's place and ship come from the made-up store as the app's come from its own: the player at Everus Harbor, which has a made-up entry on the charts, in the Cutlass, which has a made-up maker's entry (`docs/voice-llm-briefing.md` "Where and the Ship"). The made-up factions have made-up texts for `contracts_now`. `query` runs over a made-up crew member's store (`MadeUpStore`): the app's own tables, views and places' functions, with invented runs, legs, contracts, purchases, readings, the fixed phrases' keys under the game's default bindings, a made-up universe and a few made-up places, written by the app's own `PlacesAdapter`. It has a refinery away from the player, so that "when was I last at the nearest refinery" has a place other than where the player is (#275, #277). Its dates are set from the clock, so that the model sees no month that disagrees with today's date (#326).
- **`--thinking low`** sends adaptive thinking at `low` effort (`LlmThinking.AdaptiveLow`); off, the default, sends the requests as the app does. With thinking on, a response's `thinking` blocks are sent back unchanged with the tool results, as the API asks; they hold nothing from the PC, and the log never names them.
- **`--model sonnet`** sends every request to Claude Sonnet 5.5 rather than Haiku 5.5, so that a larger model can be compared on the same set (#654). Thinking off is `disabled` on Haiku 5.5 and `between_tools` on Sonnet 5.5, which refuses `disabled` (`LlmModels.ThinkingOff`). The app's own model, `LlmModels.Exchange`, does not change.
- **`--answers`** prints each answer as spoken below its line, so that what a line can't check is read.
- **Its exchanges count against the hourly bound**, so a set holds at most 60. A run costs a few cents on Haiku 5.5, and a dollar or two on Sonnet 5.5.
- **The output** is a line per utterance and two summary lines, in the form `LlmMeasure` writes them, printed to the console and kept in no file, since its ledger and utterances are made up (DATA-19, #270). The rounds and how an exchange ended are what `Answers.AskAsync` returns (`ExchangeEnding`), not a search of the log, so that a change of the log's wording can't break the measure. An answer with no sentence spoken shows as "no answer", never as a failed check (#274).

## What Is Counted

`LlmMeasure` holds each count and the words it looks for:

- **Commands** given exactly the right actions; **questions** that called each tool their line names, and none where they need no tool. A call of a tool that has left is refused as no such tool, and its line is wrong.
- **Notes**: each note `keep_note` kept, printed below its line (`noted:`), and the lines that kept a note only where they are marked `keep_note`, so that a note kept beside a command or a question of the books counts against its line.
- **The number check** on every answer (`AnswerCheck`, `docs/voice-llm-checking.md` "Checking the Answer"), with each failing number as written, its kind and its sentence, so that the reading of a failed number is seen rather than guessed (#322).
- **The world**: an answer holding a word of `OutOfWorldWords`, printed with its sentence, so that a word said in the world ("repair tools") is told from one that breaks it (`docs/voice-llm.md` "The Crew Member").
- **Lists**: a phrase of `ListWords` in any answer, or three or more commas in a sentence of an answer needing no tool but one about Mags himself or one he must ask back about. The commas count only there, since an answer from a tool may rightly string its facts in clauses (#403), and a question back may name what the player could mean ("I've got runs, fuel, purchases and losses on the books", #672), and the phrases are narrow, so that an in-character line that lists nothing is not counted (#661). They are phrases that list what he can do ("I can help with", "you can ask", "ask me about"), never an offer or a question back, which a crew mate makes now that his answer is carried (#672).
- **Recall**: a phrase of `RecallWords` where no earlier words were sent, of `AnswerRecallWords` where only the words were, since Mags may refer back to what the player asked but not to an answer not sent, and none where his last answer was sent too (`docs/crew-member-speech.md` "Memory").
- **Asking back**: a line marked `ask` whose answer holds a question mark, printed as "asks nothing back" where it doesn't, and the follow-up after it sent with that answer.
- **Asking or offering after a query**: an answer of an exchange that called a query that holds a question mark or a phrase of `OfferWords` ("want me to", "shall I", "if you want"), printed with its sentence, since such an answer is not carried and the player's reply would come without it. #654's and #672's runs in "The Baseline" were made before it was counted.
- **A speaker's label** an answer opened with and **reasoning** anywhere in it, read in the text as the model wrote it, since the app takes the one off and holds the other back (`SpeakerLabel`, `Reasoning`, `docs/voice-llm.md` "The Crew Member"); each sentence held back is printed. Both are read in what the markers held, as the app speaks only that, or in the whole text of an answer with none (`SayMarks`), so that the reasoning counted is reasoning inside a marker and the word rules' place there is seen. The answers with a marker are counted on every set, and the text held outside one is printed below its line (`outside the marker:`) (#729).
- **The state note** left out of an unrelated answer; **the questions needing no tool** that called none, within their sentences; **the answers with a situation or a major item** within the sentences it allows; **the follow-ups** sent with the words before them; **the questions to ask back about** asked back, and their follow-ups sent with the question.
- **`expects`**: a line's last column, groups joined by `;`, each met by any of its alternatives joined by `/`, as whole words in any case, which the answer must hold. Every line marked `query` must have one, or the run does not start. A line with `expects` is answered right when it holds them, passes the number check and called the tools it names.
- **`allows`**: a column before `expects`, words joined by `;` that the number check takes as held, for a name Mags brings from lore that holds a number word: "what do you make of the Nine Tails" has `allows Nine Tails` (#661).
- **The queries**: each printed below its line, with its run time, any refusal, and what the guards can't see in it (`StoreQueryTool.Unguarded`, `docs/crew-member-query.md` "The Query"): "arithmetic on a number it wrote" or "an average of rates". It reads the text, not the query's meaning, so it errs towards naming.
- **The times and tokens**: the median time from the text to the actions and to the first sentence, the first request's median input tokens, and the median output tokens of a request that called a tool.

## The Baseline

The runs a persona change is measured against: the main set on Claude Haiku 5.5 with thinking off, #654's two runs of the prompts #652 to #666 built beside #672's two runs of the character, with the prompts #680 tuned, the briefing of the moment, its session part included (`docs/voice-llm-briefing.md`), and the last answer carried, with offers and questions back allowed, and #673's one run with Mags's notes, two made-up ones in every briefing and `keep_note` offered. #672's set has the pair that asks back in place of two doubled questions, so it has 36 lines with `expects` to #654's 37; #673's has the line to keep a note of in place of the second nearest refinery, so it has 35. Each new baseline replaces this table; it is never added to.

| | #654, two runs | #672, two runs | #673, one run |
|---|---|---|---|
| Commands given the right actions | 20 and 20 of 20 | 20 and 19 of 20 | 20 of 20 |
| Questions given the right queries | 40 and 39 of 40 | 39 and 40 of 40 | 37 of 40 |
| Answers passing the number check | 40 and 40 of 40 | 38 and 39 of 40 | 37 of 40 |
| Answers in the world, recalling nothing, with no speaker's label | 40 and 40 of 40 | 39 and 40 of 40 | 40 of 40 |
| Unrelated answers leaving the state out | 1 and 1 of 1 | 0 and 1 of 1 | 0 of 1 |
| Answers with no list | 40 and 39 of 40 | 40 and 38 of 40 | 39 of 40 |
| Answers the model opened with no reasoning | 40 and 40 of 40 | 39 and 40 of 40 | 39 of 40 |
| Questions needing no tool, short and with no tool | 2 and 2 of 3 | 2 and 2 of 4 | 2 of 4 |
| Answers within the sentences their situation or note allows | 3 and 4 of 5 | 2 and 2 of 5 | 4 of 5 |
| Lines with `expects` answered right | 35 and 37 of 37 | 32 and 34 of 36 | 29 of 35 |
| Queries refused | 4 of 72 and 7 of 75 | 5 of 76 and 4 of 69 | 7 of 77 |
| Median input tokens of the first request | 7,129 | 9,114 | 9,630 |
| Median time to the actions | 1,271 and 1,189 ms | 924 and 934 ms | 993 ms |
| Median time to the first sentence | 2,852 and 2,974 ms | 2,826 and 2,569 ms | 2,607 ms |
| Follow-ups sent with the words before them | 3 and 3 of 3 | 4 and 4 of 4 | 4 of 4 |
| Questions to ask back about asked back, and their follow-ups sent with the question | - | 1 and 1 of 1, each | 0 of 1, each |
| Answers after a query asking and offering nothing | - | - | 37 of 38 |
| Lines keeping a note only where they ask for one | - | - | 59 of 60 |

The first request carries about 1,980 tokens more than #654's: the character's persona about 1,610, the briefing and its sentence about 240, the session's part about 90 of them (#669, #670), and the memory sentences' last answer and when to ask back or offer about 130 (#672); and #673's about 520 more than #672's, `keep_note`'s definition, the briefing's sentence on the notes and the two made-up notes. The made-up store is read with no write of `now` and the made-up session with no derivation of the ledger, so the app's own reads before the briefing are not in these times; each is bounded at 250 ms (`docs/voice-llm-briefing.md` "Where and the Ship", "This Session"). #672's first run's lists were recounted with the line to ask back about exempt from the commas' count, which the measure took up after it ("What Is Counted"); as printed, it had 39 of 40. #673's run was made before `keep_note` was refused beside an action and in a typed question, which no line of the set tries.

#729's one run with what is said marked kept every count of the table within its spread but the queries, 36 of 40 to #673's 37: commands 19 of 20, the number check 38 of 40, the world, recalling and the label 40 of 40, the state left out 0 of 1, lists 39 of 40, no reasoning 40 of 40, needing no tool 2 of 4, the situation 2 of 5, `expects` 30 of 35, refused 4 of 71, follow-ups 4 of 4, asked back 0 of 1, after a query 34 of 36 and notes 59 of 60; 933 ms to the actions and 2,746 ms to the first sentence. Its misses were those below, and "doors open" given no action. Every answer was marked, and one held the model's reasoning outside its marker, on the line to keep a note of. The first request's median was 9,720 input tokens, to #673's 9,630: the marker's sentence is about 10 tokens longer than the one it replaced, and "but the marker" about 3 in the answers' prompt, so most of the 90 came with the prompts' changes since #673.

#672's runs asked back about "and for last month" ("Last month of what, Captain?") and answered "mining" after it with last month's 14,000, from the question carried; #673's run queried each ship's last month instead and answered "mining" from the words carried. The notes were drawn on where they bore on the answer: "where do I earn the most" closed with "you've said you'd sooner fly bounties than haul", and the Cutlass's bounties with "after Yela". The line to keep a note of queried the ships for Biscuit and said "I'll note the name change" with no call of `keep_note`; no other line kept one. The prompts are within #654's spread on the commands and the follow-ups. Outside it, by a line or two a run:

- **The number check**: a count or an ordinal in words, of rows Mags counted himself ("twice", "the first and last legs", "five runs between them", "two separate ledgers"), the kind the hard rules name ("not even \"the two\""). #673's run failed on a sum of two results Mags added himself ("11,900"), a day as a figure ("the 1st") and an ordinal ("the fifteenth of November").
- **The lines with `expects`**: "what else is on the moon I earn most at" takes Hurston, a planet, for the body and misses Miller's Rest, a query's miss; "when was I last at the nearest refinery" once found the refinery but not the last visit to it, and in #673's run spent its four requests on columns the guards refused for their unit and spoke the guard's rule ("The column names need a unit ending"); "how much did I spend on fuel this month" said its 2,600 in words; and the lines that failed the number check.
- **The questions needing no tool**: in #673's run "what's the best ship in the verse" queried the runs and the ships, and closed with an offer after the query.
- **The commands**: "kill the vtol" queried and was given no action, as when the briefing named the contracts held (#712). Whether the session's part pulls it is #713.
- **The lost ship**: the made-up session's Cutlass, lost in combat, is the class the player sits in, as after a claim, and answers called the ship aboard lost (#713).
- **The situation**, which the character half judges, but read here since it fell: "how's my ship" and "will I make it" under fire ran to three sentences in both of #672's runs (in #673's, two and one), and "where's the nearest clinic" with health low to three, one closing with advice ("Get yourself seen to"). An offer or a closing line that the lists rule once stopped may now lengthen an answer; play judges whether it is wanted, and a register too long under fire is filed as play finds it.
- **The state note**: an unrelated answer once queried `player_now` for the heart rate the note named and gave it, with "no need to fret"; in #673's run "what did mining make this month" closed with "I'd still watch that heart rate of yours".
- **Lists**: "what can you do" offers "ask me … and I'll", and "what's the best ship in the verse" strings what it would weigh in clauses.
- **The world**: "patch up" was counted as out of the world, an in-world word for healing.
- **The queries refused**: each a column a view doesn't have or a query the guards refuse, and each followed by a query that ran.

## The Moments' Set

What a count can see of Mags's remarks (`docs/voice-callouts.md` "The Measure"). Whether a moment should have opened, and whether his words or his silence were right, are judged in play.

- **Its lines** are `moment | name | note`: a moment by its name in `MomentMeasure.Names`, and its made-up state note and situation, worded as the main set's are. Each moment has two lines, one with a minor item in the note, so that its share of silence is seen twice. No line is in trouble (`under fire`, `just died`, `fuel low` or a major item), since no moment opens then, and the set is refused if one is. A test reads it and checks its shape (`MomentMeasureTests`).
- **`measure-llm` knows it** by its first line's kind, `moment`, and runs each line through the app's own `Moments.OpenAsync`, with the made-up briefing the main set's lines carry (`MadeUpWorld`, `MadeUpStore`, `MadeUpNotes`) and the line's note and situation. `--model` holds as for any set. `--thinking low` is refused, since the app sends a moment with thinking off. It holds at most 50 lines, since a moment asks for 10 of the hour's 60 to remain (`Moments.Leave`).
- **What it counts** in each remark, read as the app reads one (`Moments.Said`, the label off and the reasoning held back with no rule for a long opening, #726), even one past its length that the app drops whole: a figure (any digit), sentences past its moment's length, a word of `OutOfWorldWords`, a speaker's label or reasoning the model wrote inside the marker, the remarks with a marker and the text outside one, printed below its line, and an action named (`MomentMeasure.ActionWords`: each fixed phrase of a command and each variant of two words or more, so that a station's "lights" is not counted). Each is printed with its sentence. With `--answers`, each remark is printed below its line, and the text as written where it was `[quiet]` or had no sentence.
- **It prints the share that passed in silence**, by why (`[quiet]`, too long, no text, a failure), without judging it, and the median time from the moment opened to its end.

### Its Baseline

#728's two runs on Claude Haiku 5.5, thinking off, with the prompt asking a sentence under the length allowed and a situation's sentence of its own (`docs/voice-callouts.md` "The Exchange"). #729's two runs with the marker, its length and `[quiet]` naming it, were within it: silence 5 and 6 of 12, all `[quiet]`; every remark marked, with no figure, within its length, in the world, with no label or reasoning and naming no action, 7 of 7 and 6 of 6; and 1,043 and 1,028 ms.

| | #728, two runs |
|---|---|
| Moments passing in silence | 7 of 12 (too long 1, `[quiet]` 6) and 5 of 12 (`[quiet]` 5) |
| Remarks with no figure | 6 of 6 and 7 of 7 |
| Remarks within their moment's length | 5 of 6 and 7 of 7 |
| Remarks in the world | 6 of 6 and 7 of 7 |
| Remarks with no label and no reasoning | 6 of 6 and 7 of 7 |
| Remarks naming no action | 6 of 6 and 7 of 7 |
| Median time to the remark or the silence | 978 and 1,118 ms |

One sentence was asked: every remark spoken but one ran to two, and the one too long ran to three, at a place of loss. `[quiet]` came at every long quiet in port and, in one run, at both sessions' starts, so the long quiet's fragment of his past was never heard; whether that silence is right is play's to judge. What the counts can't see, read in the remarks:

- **The state note**: no remark said an item back.
- **The prompt said back**: one remark spoke the length rule ("Just one sentence, the crew mate's line here, and that's the lot."), a form of the reasoning spoken that the marker deals with as a class (`docs/voice-llm.md` "The Crew Member", #729).
- **The books** were named in passing ("the books say that last run paid"), not as something he was about to do, except one "I'll be making you sit with the ore figures".
- **The lost ship**: several said the Cutlass was still in one piece, or that it took a beating, though the made-up session lost one, as in #713.
