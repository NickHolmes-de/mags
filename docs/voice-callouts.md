# What the App Says

The part of voice (`docs/voice.md`) on what the player hears: the answers and their words, when the app speaks unasked and what silences it, the app's own phrases, and the callouts.

## What the Player Hears

Quiet by default (`docs/brief.md` "Voice"): a command that was sent gets a short tone, since the game shows the result, and a command that was not sent gets a spoken clip saying why. The clips are prerecorded, so that they play at once (`docs/voice-speaking.md` "The Clips"). The callouts' clips are in "The Callouts", and the app's own phrases' in "The App's Own Phrases".

| When | What plays |
|---|---|
| Every command of an utterance sent | a short acknowledgement tone |
| Not understood, or a confirmation with nothing waiting | "Say again." |
| An utterance for the LLM, with no key | "No key for answers." |
| An utterance for the LLM, its request failed, timed out or refused, its answer held no text, or the exchange failed in any other way | "No answer came." |
| An utterance for the LLM, past 60 exchanges in the hour | "Answers are paused for now." |
| An action asked for in an exchange that called a query | "Say the command on its own." |
| A part not sent: no focus | "The game needs the focus." |
| A part not sent: no keyboard binding | "That command has no key." |
| A part not sent: refused by Windows or the game | "The game refused that." |
| No game running | "The game isn't running." |
| More than three commands | "Only the first three." |
| A clip cut at 15 seconds | "Too long." |
| The mute key refused in private mode | "Can't mute the chat." |
| A destructive command waiting | its question, such as "Eject? Say confirm." |
| A confirmation not given, or cancelled | "Cancelled." |

- **They play on the app's playback device** (`docs/voice-speaking.md` "Where the App Speaks"): to the player alone, unless the player routed it into the chat too.
- **A clip that is missing** has a Windows system sound stand in for it (`MessageBeep`): the question sound for a destructive command's question, and the exclamation sound for every other clip. The log records which clip it stands in for ("A system sound stood in for the clip no_focus"). The tone needs no file, so it always plays.
- **Every reply goes through the speaker's queue** ("The Rules"), as an answer: `BackgroundApp` turns each `Reply` of `CommandRunner`, a union with a case for each reply above and `Question(FixedPhrase Command, Ended)` the only one naming a command, into the tone or its clip, a question's clip carrying its `Ended` (`docs/voice-commands.md` "Destructive Actions"), and each `PressDropped` that `PushToTalk` raises into "Too long." or "Can't mute the chat.". The button is still held when either is raised, so the speaker plays it at the release.

## When the App Speaks Unasked

What the app says without being asked: the callouts, the debriefs and Mags's remarks at moments. Rules in the code decide when each may come, never the LLM, so that it does not chatter (`docs/brief.md` "Voice"); at a moment, the LLM decides what Mags says, or that he says nothing ("Mags's Moments"). Silence means nothing needs saying.

### The Rules

- **One voice at a time.** Everything the app says goes through one queue, `Speaker`, on a thread of its own from voice's load to the app's exit, in this order of priority: what answers the player's own utterance (the clips above and an answer), then a callout, then a debrief, then a remark ("Mags's Moments"). A callout waits for the end of an answer, and plays between two sentences of a debrief or a remark, which then goes on.
- **Nothing plays while a push-to-talk button is held**, so that the microphone never hears the app. A press stops whatever is playing at once: `PushToTalk` raises `Held` as a button comes to be held and as it is let go, and the speaker stops and waits meanwhile. A clip or an answer cut short is dropped too, since the player pressed to speak again, and so is the rest of that answer still queued: the press ends its exchange, and the speaker drops a sentence whose exchange has ended rather than speak it after the release (`docs/voice-llm.md` "One Exchange"). A callout cut short is not played again, since the player heard its start. A debrief cut short is dropped, and "debrief" asks for it again ("The App's Own Phrases"). So a tap of either button, too short to be a command, silences the app for that moment.
- **A saying that fails is dropped, and the queue goes on**: playback that fails is logged as a warning, and any other exception is logged by its type (DATA-6), as the dispatcher logs one, so that one saying can't end the speaker's thread. A voice that fails to load in any way is missing, as when its files are, so that the speaker never throws on its account.
- **An answer's sentence is checked just before it is spoken**, and dropped when its exchange has ended (`TextSaying.Exchange`), so that an answer the player moved on from says nothing more.
- **Each callout is checked again just before it plays**, and dropped if its condition no longer holds, as when the ship has refuelled while an answer played. A callout that has waited 30 seconds is dropped, since it speaks of a moment that has passed.
- **At most one callout in 30 seconds**, whichever it is, besides each callout's own limit ("The Callouts"), so that two readings crossing their thresholds together are not heard back to back. The later one waits, within its 30 seconds.
- **Only while the game runs** and the player is in the universe, for a callout, which are facts of play, not a mode. A debrief needs neither, so that a session's end is debriefed once the game has gone. Neither waits on push-to-talk: one plays though no button is picked.
- **The rules are a plain class**, `Callouts` in `Mags.Voice` (`Speaking/`), fed the readings and the ledger's events as cases of its own input union, `CalloutInput(HydrogenMinutes, FlightState, Refilled, CalloutTick, TripFuel)`, taken by an exhaustive switch, with the time, and returning the clips due, at most one at a time. So a test drives each rule with made-up readings and a made-up clock, with no game, ledger or audio. `CalloutFeed` feeds it on the dispatcher, and `BackgroundApp` passes it on: the hydrogen through `HydrogenEndurance`, `CurrentTrip`'s seat, ship and landing as a `FlightState` when they change, and the recorder's confirmed refill as `Refilled`; the stream going down is a `FlightState` out of the universe ("Hydrogen at This Burn"). A frame reaches the rules only when the flight changes, and the hydrogen only at a step of 0.01, so in steady flight neither may come for a minute or more. So `CalloutClock`, a job of the scheduler, feeds a `CalloutTick` every second while the stream is up, and the 15 seconds' hold and the 30 seconds' gap pass whether or not anything changed. Each clip due goes to the speaker as a callout, with `Callouts.StillDue` as its check before it plays.

### Silencing

- **The silent mode silences every sound**, and shows what would be said in the overlay instead (`docs/voice.md` "The Silent Mode"): what follows is what silences the speaking nobody asked for, heard or shown, and a player who wants all of voice gone quits the app from the tray.
- **The tray menu's "Callouts" and "Debriefs" items**, each with a check mark, switch each on and off. They are on until the player first switches them off, and kept in the settings, so that the choice lasts. The settings window's Audio page has a Callouts and a Debriefs switch too, which the background app keeps in step with the tray's, each way (`docs/app-pipe.md` "The Settings").
- **"Mute callouts"**, spoken, silences both until "callouts on" or until the game stops. It is held in memory only (`Callouts.Muted`), so that a mute forgotten in one session does not silence the next. A callout that falls due while muted counts as played, so that nothing stale plays once the mute ends. The tray's items are the lasting setting, kept as `callouts` and `debriefs` in the settings. `CommandRunner` hands the app's own phrases to `OwnPhrases`, in the executable's `App`, which plays "Callouts muted." or "Callouts on.", and asks `DebriefTriggers` for a debrief.
- **A press** stops what is playing ("The Rules").
- **Mags's remarks** have their own switch, the tray's "Remarks" and the Audio page's, kept as `remarks`, and "mute callouts" holds them too ("When He Never Speaks").

### The App's Own Phrases

Commands to the app, not to the game. They are matched as the fixed phrases are (`docs/voice-commands.md` "Matching"), but only as a whole utterance of their own, as the confirmations are, so that they never mix with a game's command. Nothing is sent to the game, and none reaches the LLM.

| Phrase | Variants | What it does |
|---|---|---|
| mute callouts | quiet, be quiet | Silences the callouts, the debriefs and Mags's remarks until "callouts on" or the session's end. Plays "Callouts muted." |
| callouts on | unmute callouts | Ends the mute. Plays "Callouts on." |
| debrief | debrief me, debrief run | The debrief of the last run closed this session, or of the session so far with none (`docs/voice-debriefs.md` "The Debriefs") |
| debrief session | session debrief | The debrief of the session so far |

They are kept in a table of their own beside the phrase table, so that a test checks that no phrase or variant of one is also in the other, once normalised.

### Mags's Moments

At a moment the code opens, Mags may say one thing a crew mate would, or nothing, so that he notices things and says them, not only alarms (`docs/crew-member-character.md` "What Makes a Crew Mate", initiative). The code decides when he may speak; the LLM decides what he says, or that he stays quiet. Speaking is not acting: a moment's exchange is offered no tool, so nothing it returns can reach the game. What he says at one is a **remark**. Each of the developer's choices names the question that settled it (#716 to #719).

#### The Moments

| Moment | Opens when | Its line | Length |
|---|---|---|---|
| A place of loss (#717) | Landed at a stop, settled 30 s, that a ship lost in an earlier session names as the stop at its time (`docs/ledger-measures.md` "What a Loss Cost"); once a stop a session | `Moment: landed where a ship was lost before.` | Up to two sentences |
| A close call | The `fuel low` situation held in this flight, then the ship landed or was refilled, settled 30 s | `Moment: a close call on fuel, now past.` | Up to two sentences |
| A fight over | The `under fire` situation held, then 2 minutes with neither light lit, the player seated and not dead since | `Moment: a fight just ended.` | Up to two sentences |
| Back in port | Landed at a stop, settled 30 s, at least 10 minutes after the take-off | `Moment: back in port.` | Up to two sentences |
| A long quiet in port | The `in port` situation for 20 minutes with no exchange and nothing said by the app; once a stay, which ends at a take-off or on leaving the armistice zone | `Moment: a long quiet in port.` | Up to four sentences, a fragment of his past welcome |
| A session's start | 2 minutes in the universe after the recorder's session started (`docs/ledger.md` "A Session") | `Moment: the start of a session.` | Up to two sentences |

- **The signals are those the situation and the session already read**: `CurrentTrip`'s landing, seat and ship, the situation's watch (`SituationWatch`, `docs/voice-llm-briefing.md` "The Situation"), the recorder's session and its confirmed refills, and the stop as the session's line finds it, the destination of the last jump arrived as the store of places names it (`docs/voice-llm-briefing.md` "This Session"). A stop the store doesn't name opens no moment. The stops of earlier losses are derived off the dispatcher from the ledger's records once for each session and store of places, since an earlier session's losses do not change while this one runs, and a read that failed is tried again a minute later (`LossStops`).
- **The 30 seconds settled** keep a landing that bounces, or a refill still climbing, from opening one. The 10 minutes keep a hop between pads from being "back in port".
- **A landing is one from flight**, seated throughout, so that sitting down in a ship already landed opens nothing. Each landing settled is taken once, by whichever moments it opens.
- **A session's start opens only within 10 minutes of it**, so that a session already under way when the app or the stream starts opens none.
- **A fight is over** 2 minutes after the last tick a `hit` or `misl` light was lit, seated, as the situation's watch reads them; a death since, or the player out of the seat then, opens none.
- **A long quiet** counts from the stay's start, the last line the speaker started, of whatever kind, and the last exchange of the player's, spoken or typed, and none opens while one is in flight.
- **One at a time**: when two open together, the first in the table's order is taken and the rest dropped, so that landing at a place of loss after a close call is one moment, not three. A moment dropped is not held for later, since it speaks of a moment that passes.
- **Not a moment**, each for its reason:
  - **A run paid**: the run's debrief is that moment. It speaks within 2 minutes of the run's close (`docs/voice-debriefs.md` "When One Is Given"), so a remark too would be a second saying about one run; the debrief stays the figures, and the next exchange's `just paid` register carries the mood (#716). Should play show the debrief doesn't sound like him, its prompt may allow one wry clause of his own, by an edit.
  - **A death**: the respawn's screens are up, and a line nobody asked for then risks a jibe at a loss, which he never makes (`docs/crew-member-character.md` "His Flaws"). The `just died` register serves the player's own question. Play shows whether one is missed.
  - **A goal met or a reminder due**: said in a fixed form, with no LLM (`docs/crew-member-speech.md` "Unasked Speech").
  - **A grudge against a faction or a ship**: his grudges against places are the ledger's places of loss, earned by what happened and with nothing new kept (#717). No source the code can read gives one against a faction or a ship, and a faction's name pulled commands off course in the briefing (#712). His notes, in every briefing, may still colour a remark at any moment. A list of grudges kept in the store is worth building only if play shows the places of loss are too few.
  - **What the HUD shows**: the state is never spoken unasked ("What Is Not a Callout"), and a remark never says the state note's items.
- **A moment is added** only with its row here and its reason, as a callout is.

#### The Exchange

- **One request**, made by `Moments` in `Mags.Voice` (`Llm/`), beside `Debriefs`, with a system prompt of its own and **no tools**, so that nothing it returns can act in the game (GAME-11, GAME-15) and no query brings in a figure or text from the game.
- **The system prompt**, `Moments.SystemPrompt`, one for every moment so that it is cached as one, opens with the persona (`docs/crew-member-speech.md` "The Persona"), then says: nobody asked, and the first message's last line names a moment; he may say one thing a crew mate would say at it, or nothing, and nothing is often right; to say nothing, he writes `[quiet]` alone, with no marker; a remark is a line said in passing, the marker holding one sentence and never a second, or up to three at a long quiet in port, where a fragment of his past is welcome, and one longer is never heard; no figure, since he was given none; never what he is doing or will do, the books, the charts and the stores included; nothing of how the ship has held up, since he was told nothing of it; the moment itself never said back as a report ("you've landed"); and the state note is his to know, never to say, not even in passing. Then the briefing's sentence, as an answer's prompt has it (`Answers.BriefingSentence`), and a situation's sentence of its own (`Moments.SituationSentence`), which sets only how he speaks in the registers a moment can open in, never how long. The answers' sentence is not used, since its "in port, up to five sentences" ran every remark past its length (#728).
- **The length asked is a sentence under the length allowed**: one sentence where the table allows two, and three where it allows four, since asked for the length allowed Haiku 5.5 ran past it, and asked for one and "never a second", as an answer under fire is (`docs/voice-llm-briefing.md` "The Situation"), it kept within two (#728). The table's length stays the check, so that a second sentence is still heard. The length and `[quiet]` name the marker, since with the marker asked for and neither naming it, the remarks ran past their length and `[quiet]` came far less often, outside the moments' baseline, and naming it brought both back within it (`docs/voice-llm-models.md` "Its Baseline", #729).
- **The first message**: today's date, the whole briefing an answer carries (`docs/voice-llm-briefing.md` "The Briefing"), with its notes, state note and situation, read as an answer's is (`Answers.BriefingAsync`), then the moment's line in place of "The player said:", followed by the length asked and how to say nothing, so that the length is the last thing the model reads ("Moment: back in port. One sentence and never a second, or [quiet]."). The line is a fixed phrase from `MomentTable` (`MomentTable.Row.Sent`), leaving only as the allow-list's enum (`LlmAllowList.Moment`, DATA-17's test), so it holds no text from the game and no figure. Nothing of an earlier exchange is sent, since DATA-31 carries the player's words to their next question only.
- **The model** is the answers' (`docs/voice-llm-models.md` "The Model for Each Job"), so that the week of play on each model judges his answers and his remarks together. Thinking off, `max_tokens` 200, and CLOUD-4's 15 and 30 seconds.
- **What the code does with the text**: only what its markers hold, or the whole text with none (`SayMarks`, `docs/voice-llm.md` "The Crew Member"), then the speaker's label taken off and the reasoning held back, as an answer's, but for the rule after a long opening, since a remark may rightly speak no word to the player ("Home again.") (`docs/voice-llm.md` "The Crew Member"). Then it is **silence** when it is empty, holds `[quiet]` anywhere, in any case, or was only reasoning, and when it runs past its length: the length is checked whole before any of it is spoken, as a debrief's is, and a remark too long is dropped, never cut. There is no fallback: silence is the fallback. A failed request, a timeout or a refusal is silence too, with no clip, since nobody asked.
- **Its figures are not checked**, as an answer's are not (`CLAUDE.md` "Ground Rules"): he was given none, the prompt asks for none, and the measure counts any he writes ("The Measure").
- **A remark spoken** goes to the speaker as one `TextSaying` of priority `Remark`, said through the speaker's seam sentence by sentence, with its exchange's token, is shown in the overlay's voice panel and its history as an answer's sentences are, and is carried to the next exchange as his last answer (#719): once its first sentence is heard (`TextSaying.Begun`), so that one dropped unheard behind an answer or a debrief, or by a press, is not, `FollowUps.Remarked` holds it, sent in a line `You said last, unasked: "…"`, in place of any answer held, with no words of the player's added, and its five minutes start at its end, so that "go on then" after "Fancy a bevvy, la?" is understood. It holds no text from the game, being written from the briefing and the moment's fixed words, as an answer that called no query is from the player's words and the briefing. DATA-31 names it, and GAME-16's sentence on the last answer (`docs/security/player-data.md`, `docs/security/the-game.md`). A moment passed in silence changes nothing held.
- **No note is kept**: `keep_note` is not offered, since a moment holds nothing the player said (DATA-32).
- **The transcript** (`docs/app-files.md` "The Transcript") records a moment's exchange as it does any other, its `source` `moment`, its `words` the moment's line as it was sent and its `ending` the log's, which says whether it passed in silence and why, so that the developer reads what he said and when he kept quiet.

#### The Bounds

- **At most 4 moments in any 60 minutes, and at least 10 minutes between two**, counting each moment opened, whether it ended in a remark or in silence, since each costs a request. One that opens outside the bounds is dropped. So a moment is an event of play, and an hour of play hears a few remarks at most.
- **It shares CLOUD-7's hourly bound**: a moment is an exchange (`docs/security/cloud-services.md`), counted among the 60 as a debrief is (`ExchangeBudget`), and makes its request only while at least 10 of the hour's 60 remain (`Moments.Leave`), so that a remark never costs the player an answer.
- **The worst hour is unchanged** (`docs/voice-llm-checking.md` "The Cost of the Worst Hour"): moments count within the 60 exchanges, and each makes one request where an exchange may make four, so they can only lower it.
- **A usual moment** is one request of the persona, the briefing and the moment, a few thousand tokens in and under 200 out. Ten minutes apart, the cache has lapsed, so each writes its system prompt anew; four an hour cost well under a cent on Haiku 5.5.

#### When He Never Speaks

A moment opens only when all of these hold, and is dropped when any fails, never held:

- **The game runs** and the player is in the universe with the stream up, as for a callout.
- **Not in trouble**: no `under fire`, `just died` or `fuel low` situation, and no major item in the state note (`docs/crew-member-speech.md` "The Tone From the Situation"), since a remark then is noise.
- **Not over anyone**: no push-to-talk button held; no exchange of the player's in flight, its answer queued or playing, or one ended in the last 2 minutes; no debrief due, waiting or playing; and no callout waiting or playing. So he never talks over the player or a warning.
- **Not in the silent mode** (`docs/voice.md` "The Silent Mode"): a remark only shown would be a line of text nobody asked for over the game.
- **A voice that speaks** behind the speaker's seam (`Speaker.HasVoice`, `docs/voice-speaking.md` "The Speaking Voice"), so that no request is made for a remark that can't be heard (#402's case for the debriefs). With no voice for now, no moment opens, and the Remarks switch says nothing of it, which waits on #744.
- **A key set**: without one, or offline, a moment passes with no request and no clip.
- **"Remarks" on and no mute** (#718): the tray's "Remarks" item, with a check mark, and the Audio page's Remarks switch, kept in step as the callouts' and debriefs' are, on until the player first switches it off and kept in the settings as `remarks`, so that a player may keep the callouts' warnings and lose Mags's remarks, or the other way round, as the debriefs have a switch of their own; and no "mute callouts" ("quiet", "be quiet"), which holds remarks until "callouts on" or the game's stop, since "be quiet" said to Mags must quiet him. The app gives both together as `BackgroundApp.RemarksWanted` (`RemarkSwitch.Wanted` of the setting and `Callouts.Muted`), which `MomentWatch` reads as each moment falls due, so that a change takes effect at once.
- **Within the bounds** above.

Once opened:

- **Its exchange ends as a player's does**, at a press, any utterance, a typed question or the shutdown (`docs/voice-llm.md` "One Exchange"), and its remark is dropped, since the player moved on. Its token is `CommandRunner.MomentExchange`'s, which a new moment's ends too, and is never the exchange in flight, so that a "cancel" never counts it.
- **Checked again just before it plays**, as a callout is (`TextSaying.StillDue`): dropped when the situation was trouble at the last tick, a mute or the switch has silenced it, or it has waited 30 seconds (`Speaker.RemarkWait`).
- **A press cuts it**, and it is not played again; the rest of it is dropped with its exchange. A press that finds only a remark cut no answer, so a "cancel" said then is answered as when nothing waits (`Speaker.Hold`).

#### In the Queue

- **A remark comes last** (`SpeechPriority.Remark`): after an answer, a callout and a debrief ("The Rules"), and before the Audio page's work. An answer or a callout plays between two of its sentences, as between a debrief's, and it goes on after, unless its exchange has ended.
- **It does not count towards the 30 seconds between callouts**, so that a remark never holds a warning back: the gap is `Callouts`' own, kept from the callouts it gave, and no remark reaches it.

#### The Measure

- **Judged in play**: whether a moment should have opened, and whether his silence or his words were right, are the developer's, noted after a session as the character's moments are (`docs/crew-member-character.md` "How He Is Judged"), and filed by kind.
- **What a count can see, `measure-llm` counts**: a set of its own, `tests/Mags.Tests/Voice/llm-moments-set.txt`, each moment twice with a made-up briefing, state note and situation, read with `--answers`, counting a figure (any digit), sentences past the moment's length, an out-of-world word (`LlmMeasure.OutOfWorldWords`), a label or reasoning the model wrote inside the marker, a remark with no marker and the text outside one, and an action named, and printing the share that passed in silence without judging it (`MomentMeasure`). It guards the function half only: no figure, the length, and the code's reading of `[quiet]`. How it runs and its baseline are `docs/voice-llm-models.md` "The Moments' Set".

#### The Code

- **`MomentWatch`**, in the executable's `App`, a plain class as `Callouts` is, fed on the dispatcher with its own input union, `MomentInput`: a `MomentTick` each second from `CalloutClock` with what the game shows (`MomentNow`: in the universe, the session, the seat, the landing, the stop's key, in port, a fire light lit, the fuel low, the last death and trouble), and `MomentNow.Away` as the stream goes down; the recorder's hydrogen refills; each exchange of the player's as it starts and ends; each line the speaker starts; and the stops of earlier losses. A tick gives the moments due, the first in the table's order opened or dropped by the first rule that fails, in the order of "When He Never Speaks", and the rest dropped as one at a time, or by that rule when the first was dropped. Exchanges in flight are counted, so that one the player moved on from, ending after the next began, never clears it, and a take-off forgets a fuel scare that opened no close call. What a moment must find besides the game (`MomentGate`: a button held, an answer, a debrief or a callout queued or playing, a debrief due, the silent mode, the voice, the key and the switch) is read only as one falls due, from `Speaker.Busy`, `DebriefTriggers.Busy` and the settings. So a test drives each moment opening, the order, the bounds and each case of never with a made-up clock, with no game, ledger or LLM (`MomentWatchTests`).
- **`BackgroundApp`** builds `MomentNow` from the same readings as the situation, derives the stops of earlier losses with `LossStops`, and runs a moment opened off the dispatcher with `Moments.OpenAsync`, its exchange's token and its check before it plays.
- **`Moments`**, in `Mags.Voice` (`Llm/`), builds the request, sends it through `LlmSender` and `ExchangeBudget` as the debriefs do, and gives a remark or silence: `OpenAsync(Moment, CancellationToken)` returns a `MomentOutcome`. `Moment` is the enum of the moments, and `MomentTable` holds each one's line and its most sentences. Its tests (`MomentsTests`) drive a remark, each case of silence, the request's shape and the remark carried, with a made-up LLM.
- **The log** says "A moment opened", "A remark was queued", whose speaking the speaker's line of `Remark` text gives, or "A moment passed in silence" with why (`[quiet]`, no text, too long, no key, the hourly bound, failed, timed out, the player moved on), and "A moment was dropped, since …" with which rule dropped it (`MomentWatch.Words`), and "A remark was dropped, since …" when the check before it plays fails, never which moment nor any word (DATA-19).

## The Callouts

Each callout speaks a derived reading (`docs/brief.md` "Derived Readings") at a moment it matters, and passes the test for a feature: it says what the game does not show. The game shows the hydrogen as a share of the tank, but not how long it lasts at this burn, nor what the next trip usually takes.

### Hydrogen at This Burn

| | |
|---|---|
| **The reading** | The minutes of hydrogen left at the current burn: the hydrogen now over its fall per minute |
| **Computed** | `HydrogenEndurance`, in `src/Backend/Mags.Core/GameState/`, from the game-state layer's `hydrogen_fuel` (`docs/telemetry-signals.md` "Readings"), fed by `CalloutFeed`, so that the overlay's hydrogen panel takes the same reading (`docs/overlay.md` "Hydrogen"), and the Stream Deck later |
| **Triggers** | The minutes left fall below 10, then 5, then 2, and stay below for 15 seconds |
| **Plays** | "Hydrogen for ten minutes at this burn.", and the same for five and two |
| **Repeats** | Each threshold once, until the minutes left rise above one and a half times it, or the tank is refilled, or the player lands |
| **Only while** | Seated as `PILOT`, not landed, with a reading |

- **The fall** is measured over the last 3 minutes of flight, from the times the reading crossed its steps. The reading moves in steps of 0.01 of the tank, so the fall is the drop between the first and the last step crossed in the window, over the time between them. With fewer than two steps crossed, or less than 60 seconds between them, there is no reading, since the burn is too slow to measure or the flight has just begun. A slow burn then says nothing, which is right: its fuel lasts.
- **It starts again** at a landing or a take-off, a refill, a change of ship, the stream going down, or leaving the seat, so that a rate from another moment is never used. The take-off keeps a refuel's rise out of the flight's window even when the refill was too small or too short to count.
- **The ship, the seat and the landing have one owner**, `CurrentTrip` (`src/Backend/Mags.Ledger/`), with `Seats.IsPilotSeated` as the one rule for sitting as the pilot, which the ledger's context reads too. The landing is the frame's flag as it is, not held for 2 s as the ledger's is, so that the callouts see it at once. So `ship_now`, `trip_fuel` and the trip's callout read one ship, and forget it at the same moment: when the stream ends, the game stops, or the player joins or leaves a server.
- **A refill is the recorder's**: a rise of 0.02 or more in all while landed and powered, settled for 5 s (`RefillWatch`, `docs/ledger-legs.md` "The Ship's Fuel"). The recorder raises `Refilled` for each it confirms, of either fuel and in or out of a session, so that a refuel that climbs one step at a time counts for the callouts as it does in the ledger. `HydrogenEndurance` keeps no refill rule of its own. A rise in flight, as a scoop's, is no refill.
- **The code**: `CalloutFeed`, in the executable's `App`, takes every input of the recorder's after the recorder, hands it to `CurrentTrip`, and passes the callouts a `FlightState` when the ship, the seat, the landing or the stream changes, a `HydrogenMinutes` at each, and a `Refilled` at each confirmed refill, from the app's start. The reading's tool asks it for the hydrogen now on the dispatcher. Its tests drive it without the app.
- **The 15 seconds** keep a burst of boost from calling, since a few seconds at full burn would cross a threshold and come straight back.
- **The thresholds are fixed**, so that the number is part of the clip (`docs/voice-speaking.md` "The Clips").

### Fuel for the Trip


| | |
|---|---|
| **The reading** | The fuel the next leg usually takes in this ship, against what is in the tank |
| **Computed** | `LedgerLegs.Usual` (`docs/ledger-measures.md` "The Fuel a Leg Usually Takes"), run by the executable with the ship, the stop, the target's destination and the fuel now from `CurrentTrip`, as `trip_fuel` is (`docs/voice-llm-views.md` "The Ledger's Views") |
| **Triggers** | A quantum target is set while at a named stop, a jump's or, with none in the session, the route line's start (`docs/ledger-measures.md` "The Fuel a Leg Usually Takes"), and the route has three legs or more in this ship |
| **Plays** | "Not enough hydrogen for this trip." when the tank would run dry on a usual leg (what is left after the median is below 0). "Hydrogen is tight for this trip." when only the leg that used the most would run it dry. Nothing when both leave fuel. On 5.0, the same for the quantum fuel |
| **Repeats** | Once for each destination targeted, and again only for a target set after a refill or 10 minutes later |
| **Only while** | Seated as `PILOT`, at a stop |

- **Quiet when the fuel is enough**, so that it speaks only to warn. "Will I make it" asks the figures of the LLM through `query` over `trip_fuel`, and a debrief can name them.
- **The kinds without a reading now**, as the quantum fuel on 4.10, give no callout.
- **The code**: the executable's `BackgroundApp` hands each `Game.log` line of a target set with a named destination, and each route line, after `CurrentTrip` has followed it, to `TripFuelCheck`. With no stop a jump named, it pairs the target with the route line beside it, before or after, as the recorder does (`docs/ledger.md` "The Context"), and checks from the route's start once both have come. While the player sits as the pilot at a named stop, it loads the ledger's records off the dispatcher, works out `TripFuelCheck.Kinds` (each kind with a median and a reading now, and what would be left after the median and after the most), and posts them to the dispatcher as `TripFuel`, a case of the callouts' input. Each kind carries the legs it is drawn from, the median, the most, and what is left after each, so that the overlay's trip fuel panel shows the same check (`docs/overlay.md` "Trip Fuel"). `Callouts` picks the clips: `hydrogen_not_enough` or `hydrogen_tight`, and `quantum_not_enough` or `quantum_tight`, each kind after the 30-second gap. It keeps the time of each destination's last callout, forgotten at a refill of either fuel as the recorder confirms it ("Hydrogen at This Burn"), which also drops a trip's callout waiting. One due while silenced counts as played.

### What Is Not a Callout

- **Seconds of boost left**: the boost bar is on the HUD where the player's eyes are, and in the few seconds a boost lasts a spoken callout would come too late. It fails the test as a callout, and as an overlay panel (`docs/overlay.md` "Which Pass the Test").
- **The hydrogen or quantum fuel as a share**, the countermeasures, the shields and the hull: the HUD shows each.
- **The player's and the ship's state**, as `player_now`, `ship_now` and `warnings_now` hold it: the HUD shows each field, so it is said only when the player asks, or woven into the answer to a question it bears on (`docs/voice-llm-briefing.md` "The State Note"), and a band crossing a threshold plays nothing (`docs/voice-llm-readings.md` "The Game's Readings as Views").
- **A run's result**: the debrief at a run's end says it (`docs/voice-debriefs.md` "The Debriefs").
- **A callout is added** only with its table here, its reason against the test, and its reading's place in the code.
