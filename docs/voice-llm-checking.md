# Checking the Answer and Its Limits

The part of voice (`docs/voice.md`) on how the LLM's answer is spoken and bounded: the number check `measure-llm` runs on it, the limits, and the cost of the worst hour.

## Checking the Answer

- **A sentence ends** at a stop (`.`, `!` or `?`) followed by white space, by one rule, `Sentence` in `Mags.Core`, which the streamed answer, the voice's sentences and a place's capped description (`docs/locations.md` "What Is Kept") share, so that the three never split a text differently.
  - **A full stop after an abbreviation the game's names use ends none**: "Sr.", "Jr.", "St." and "Mk." never, and "No." only when no digit follows its space, so that "Sr. Contractor" stays in one sentence and "No. You need…" still splits. Only the letters just before the stop are read, with their case, so that "Str." or "Test." ends a sentence.
  - **The streamed answer waits on "No." and its space** at the end of what has come, until the next piece or the response's end, so that "No. 3" is not split before its digit has come. Any other stop is judged as soon as the space after it has come, so that the first sentence is spoken no later.
- **The app speaks every sentence as the LLM wrote it**: no sentence is checked before it is spoken, no answer is cut for a number, and a debrief is not replaced by its template for one, when it keeps to its length (`docs/voice-debriefs.md` "How It Is Worded"). So a figure the model works out, rounds, misreads or recalls is spoken as written, and the player can't tell it from a right one. CLOUD-10, which required the check in the app, is withdrawn.
- **Why the app runs no check**: in the app it cut far more right answers than it caught wrong ones. Of the 17 bugs it caused, 11 cut a right answer, 3 were holes it let through, and 3 caught a figure the model worked out, and each false alarm mended by a new rule was followed by the next (#499).
- **What keeps the figures right** is not a check: the code computes and rounds every figure it gives the LLM (`docs/crew-member-query.md` "The Query"), and the system prompt asks for each figure copied as given and for none worked out (`Answers.SystemPrompt`, with `DateSentence` and `CountSentence`, and `query`'s description, with `LlmTools.QuerySentence`).
- **`measure-llm` keeps the number check as a measure** (`AnswerCheck`, over `NumberCheck`): once an answer is spoken, each of its sentences is checked against what the exchange's queries gave, every sentence that fails is reported, and the answer is scored whole, none cut. A rise in that count after a change of prompt, model or view is the sign to look at. The rest of this section is that check's rules.
- **The check stays strict** (#327): a false alarm is removed at its source, as a quartile's "half" is by `middle_half` (`docs/crew-member-query.md` "The Query", #432), never by allowing more in the check, so that a worked-out figure still can't pass.

**What a sentence must hold to pass**: every number in it, in digits or in words, must be one that a query of the exchange returned, as returned, or a checked input of a call. What the player said counts for nothing, so that "yes, you made 50,000" fails where only the question held 50,000.

- **A checked input** (#428): of a `query` that ran, once `LlmTools.Parse` has accepted the call, what it asked for, never a figure of its result: its outer select's `LIMIT` when that is one bare literal of 20 or less, so that "your last three runs" passes under `LIMIT 3`, and each date or month of the calendar it wrote in the tools' form in a single-quoted string, whole, so that "2026-11" passes after `WHERE month = '2026-11'`, but for one in the outer `ORDER BY` (below). One in a quoted name or a blob allows nothing; so does a `LIMIT` over 20 or more than a bare literal, and a subquery's `LIMIT` is never the call's.
- **Names are taken out first**, so that a digit in a name is not read as a figure: the values of a query's columns that hold names (`StoreQueryRun.Names`), the fields `NumberCheck.NameFields` names in a record of the allow-list, and each name the names' line sent (`UniverseNames.NamesSent`, `AnswerCheck.Named`, #521). So is each word of such a name with a letter before its first digit (`F7C-M` in "Anvil F7C-M Super Hornet"), as a whole word, so that part of a name said is not a figure (#499), while "C20" keeps its 20 where a name holds `C2`. A word that starts with its digits is not, so that "Stanton 3" doesn't let a 3 pass anywhere.
- **A number in words counts as the number it names**, so that "twelve thousand" can't slip past. "And" is part of a number only after "hundred", "thousand", "million" or "billion", so that "five and three runs" is two numbers (#438), and neither joins across punctuation. An ordinal counts too ("third" is 3), but "second" as a unit of time, straight after "per" or after "a", "each" or "every" at the end of a clause, so that "21,600 points per second" checks only 21,600 (#490). So do a fraction ("half" is 0.5), a multiple ("twice" and "double" are 2, "a couple" 2) and a dozen, since each is a ratio or a rounding the LLM would have worked out: "about half the tank" fails where the tool said 48%. A lone "one" is not a number, since it is so often a pronoun; "one hundred" is, and so is "one" after a number and "and".
- **A number's sign is part of it**: a minus sign right before the digits, or "minus" or "negative" before a number, makes it negative, in the results as in the sentence, so that "a loss of 3,400" fails where the tool gave -3,400. A hyphen after a letter or a digit is not a sign, so that `tier-2` reads as 2.
- **A date or month in the tools' form** (`2026-11-28`, `2026-11`) is one figure, and passes only where it is today's, one a `query` wrote, or one a result holds. A month by its full name with its year ("November 2026") passes where that month in the tools' form would (#527), since it names the same month and the voice says the tools' form so anyway; its year is still read as a number too. A year said alone is no such figure: "in 2026" fails after `WHERE month = '2026-11'`. A date written any other way ("the 28th") is read as numbers, and fails unless they are allowed (#257). The system prompt still asks for the tools' form, or "today" or "this month" (`Answers.DateSentence`, #430), since the voice says it in words anyway (`docs/voice-speaking.md` "The Speaking Voice").

**A `query`'s result allows only what the store worked out**: its runner, `StoreQueryTool`, gives the check the values of the rows sent and the count, never the columns' names, which the query wrote, and never a computed value equal to a number the query wrote, so that `SELECT 50000 AS profit_auec` sends 50,000 but doesn't allow it. A plain column's values come from the store, and are allowed whatever the query filtered on.

- **The query's numbers** (`QueryNumbers`) are found by size, without their sign, skipping comments and bare names: decimal and hexadecimal literals with their separators and exponents, and the numbers in strings, quoted names and blobs. A computed value equal to one, as SQLite gave it or as it is rounded to be sent, is not allowed. A query that joins text with `||` outside its strings allows no computed value at all, since it can build a number from pieces. A date or month in a string counts as its year alone, the only part SQLite turns into a value.
- **The outer bound**: a literal straight after the outer select's `LIMIT` or `OFFSET`, or after the comma of `LIMIT 10, 5`, is left out, since it bounds the rows sent and is never a value, so that a computed count of 5 (`count(*)`) under `LIMIT 5` still passes; the row count is not ("The row count", below). One in brackets stays in, since a subquery's `LIMIT` sets what its outer select counts, and so does one beside an arithmetic operator.
- **The outer `ORDER BY`**, from its `BY` to its `LIMIT` or the end, is kept apart (#552): where every row is sent and the outer select has no `LIMIT`, the order picks no row, so its numbers withhold nothing; otherwise it can choose a value (`ORDER BY abs(x - 50000) LIMIT 1`), so they withhold as the rest of the query's do. They never set a count, and its dates are no input of the call. A subquery's or a window's `ORDER BY` stays in.
- **The row count** is the one figure the outer bound sets, so it, and the count of the rows not sent, is sent but not allowed when it equals a number the query wrote, a bound included, or under a bound that lets the query choose any count (more than bare literals, or an offset other than 0), so that `SELECT activity FROM runs a, runs b, runs c LIMIT 50000` can't pass off 50,000. A query that joins text allows no count either.
- **It reads no number's role**, so a true figure that happens to equal one the query wrote is withheld too: a 0 of `coalesce(sum(x), 0)` when nothing was made, or a count of 5 filtered on `run = 5`. It errs on the side of a failure. A refused query allows nothing, since its note may quote what the query wrote.

**What `measure-llm` prints**:

- **The number that failed** is the first number or date of a failing sentence the check does not allow, as written in it (`48%`, `twelve thousand`, `2026-11-29`): `NumberCheck.FirstFailure` names it, and `AnswerCheck.Failures` gives it with its sentence, for every sentence that fails, to the console only, since its ledger and utterances are made up (#270, #322). The background app runs no check, so nothing of it reaches the app's log.
- **Its kind** is one of a fixed set, `FigureKind`, taken from how the check read it, never from its text: "a figure in digits", "a date or month", "a fraction or multiple", "an ordinal" or "a number in words" (`fails at "twice", a fraction or multiple`).

**What is spoken**:

- **The text is spoken as plain text** (CLOUD-11), with the characters GAME-13 replaces taken out, through #141.
- **An answer that would run long** is cut by the output cap (CLOUD-6), and the system prompt asks for a length set by the moment (`docs/crew-member-speech.md` "How the Prompts Are Built").

## The Limits

The bounds of T29, as the design applies them (`docs/security/cloud-services.md` "The Bounds on Requests"). Each one reached ends only its exchange, and the fixed phrases go on working.

| Bound | How it is applied | The player hears |
|---|---|---|
| No retries (CLOUD-3) | One `HttpClient` request per round; a failure ends the exchange | "No answer came." |
| 15 s a request, 30 s an exchange (CLOUD-4) | Two cancellation tokens, the exchange's from the button's release: the recogniser puts the release's timestamp on the `Unmatched` text, and `Answers.AskAsync` bounds the exchange by what is left of the 30 s, so that the recognition and the queue before it count. With none left, no request is sent | "No answer came." |
| Four requests an exchange (CLOUD-5) | The fourth is sent with `tool_choice` `none` (`docs/voice-llm.md` "One Exchange") | The answer it gives |
| 1,024 output tokens (CLOUD-6) | `max_tokens` on every request | The answer as far as it got |
| 60 exchanges in 60 minutes (CLOUD-7) | The start times of the last hour's exchanges, kept in memory; one past the count starts no request | "Answers are paused for now." |
| The spending limit (CLOUD-8) | Said by the command that sets the key (`docs/voice-llm-allow-list.md` "The Keys") | — |
| A response's size (CLOUD-9) | Refused beyond 256 KiB, streamed or not, where an answer of 1,024 tokens with its stream's framing is under 32 KiB | "No answer came." |
| A request's size | The code refuses to send a request over 48 KiB, which its bounds on a result keep it under | "No answer came." |
| A query's own bounds (`docs/crew-member-query.md` "The Query") | One statement of at most 2 KiB, run for at most 250 ms, with a result of at most 20 rows and 8 KiB, as every tool's (`docs/voice-llm-views.md` "The Store's Query") | Nothing at once: the LLM gets an error result, and may write the query again within the four requests |

An exchange that starts counts against CLOUD-7, whether it ends in an answer or not, so that a loop of failing requests is bounded too.

## The Cost of the Worst Hour

CLOUD-5 to CLOUD-7 bound the worst hour at 240 requests to the LLM. A request is at most 48 KiB, which is at most 16,384 input tokens, taking a token as three bytes of JSON or more, and at most 1,024 output tokens. With the prices ADR 0012 lists:

| Models | Input | Output | The worst hour |
|---|---|---|---|
| Haiku 5.5 for every request | 3.93 M tokens: $0.39 | 0.25 M tokens: $0.12 | **$0.52** |
| Haiku 5.5 for the first of each exchange, Sonnet 5.5 for the rest | Haiku $0.10, Sonnet $5.90 | Haiku $0.03, Sonnet $1.84 | **$7.87** |
| Sonnet 5.5 for every request, as `measure-llm --model sonnet` runs (`docs/voice-llm-models.md` "The Model for Each Job") | 3.93 M tokens: $7.86 | 0.25 M tokens: $2.46 | **$10.32** |

Thinking at `low` effort leaves the worst hour as it is, since its thinking counts within each request's 1,024 output tokens, and the thinking blocks sent back with a tool's result count within the request's 48 KiB, which bounds the input.

A usual exchange, a command or a question of two requests of about 9,000 input tokens and 150 output tokens each on Haiku 5.5, costs at most about a quarter of a cent, when both write the prefix to the cache, and less when they read it. The worst hour is a loop that the hourly bound ends, and the service's spending limit bounds the month (CLOUD-8).

- **Cached reads lower it** (`docs/voice-llm.md` "One Exchange", #204): the tools and the system prompt, about 8,700 tokens (`docs/voice-llm-models.md` "The Baseline"), taken here as 9,000 so that the figures stay a bound, are written to the cache at about 1.25 times the input price and read from it at about a tenth, for 5 minutes after each use. In a loop the hourly bound ends, every request after the first in 5 minutes reads them, so the table above, which prices all input as read anew, stays an upper bound.
- **The largest request nears the 48 KiB bound**: the cached prefix, up to three results of 8 KiB and three queries of up to 2 KiB. The bound and `query`'s description's length are kept. Should the measuring or the log show a request refused for its size, `MessagesClient.LargestRequest` is raised by hand to 64 KiB, and the worst hour becomes $0.64 with Haiku 5.5 for every request (from $0.52) and $9.86 with Sonnet 5.5 after the first (from $7.87); CLOUD-5 to CLOUD-7 are unchanged (#391).
- **A query costs output tokens**: about 50 to 150 for its SQL, up to about three quarters of a second at Haiku 5.5's pace. Its run on the PC is bounded at 250 ms, and most take a few milliseconds.
- **A refused query costs a round** of the exchange's four, about a second and a half.
- **The one case it can raise** is a cache write on every request, the premium on the cached prefix alone: at most 0.25 × 9,000 tokens × 240 requests at Haiku 5.5's input price, under $0.06, and 0.25 × 9,000 × 180 requests at Sonnet 5.5's, under $0.85 on its share, with Haiku 5.5's 60 first requests under $0.02 more, well inside what the reads save. A debrief's prompt is under the 512 tokens the cache needs, so it is neither written nor read, and costs as before.
