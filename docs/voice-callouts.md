# What the App Says

The part of voice (`docs/voice.md`) on what the player hears: the answers and their words, when the app speaks unasked and what silences it, the app's own phrases, and the callouts.

## What the Player Hears

Quiet by default (`docs/brief.md` "Voice"): a command that was sent gets a short tone, since the game shows the result, and a command that was not sent gets a spoken clip saying why. The clips are prerecorded in the Kokoro voice, so that they play at once (`docs/voice-speaking.md` "The Clips"). The callouts' clips are in "The Callouts", and the app's own phrases' in "The App's Own Phrases".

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

What the app says without being asked: the callouts and the debriefs. Rules in the code decide each one, never the LLM, so that it does not chatter (`docs/brief.md` "Voice"). Silence means nothing needs saying.

### The Rules

- **One voice at a time.** Everything the app says goes through one queue, `Speaker`, on a thread of its own from voice's load to the app's exit, in this order of priority: what answers the player's own utterance (the clips above and an answer), then a callout, then a debrief. A callout waits for the end of an answer, and plays between two sentences of a debrief, which then goes on. The Audio page's clips and test speech are work on the same thread, after all of these, a clip or a part at a time (`docs/voice-speaking.md` "The Clips").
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

### The App's Own Phrases

Commands to the app, not to the game. They are matched as the fixed phrases are (`docs/voice-commands.md` "Matching"), but only as a whole utterance of their own, as the confirmations are, so that they never mix with a game's command. Nothing is sent to the game, and none reaches the LLM.

| Phrase | Variants | What it does |
|---|---|---|
| mute callouts | quiet, be quiet | Silences the callouts and the debriefs until "callouts on" or the session's end. Plays "Callouts muted." |
| callouts on | unmute callouts | Ends the mute. Plays "Callouts on." |
| debrief | debrief me, debrief run | The debrief of the last run closed this session, or of the session so far with none (`docs/voice-debriefs.md` "The Debriefs") |
| debrief session | session debrief | The debrief of the session so far |

They are kept in a table of their own beside the phrase table, so that a test checks that no phrase or variant of one is also in the other, once normalised.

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
