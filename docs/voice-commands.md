# Voice Commands

The part of voice (`docs/voice.md`) on spoken commands: the fixed phrases and how they are matched, carrying out a command, and confirming a destructive one.

## The Fixed Phrases

Common and urgent commands, recognised on the PC, so that they are instant and work offline (`docs/brief.md` "Voice"). Each must pass the test for a feature: it saves the player a step the game makes hard. Each of these is an action on the keyboard that the player needs at a moment when both hands fly, on the approach, in a fight or in an emergency, so that reaching for the key costs control of the ship. An action already on the stick by default, such as boost or quantum travel, fails the test.

### The First List

Each phrase maps to exactly one action of the bindings table, known by its action map and name (GAME-15, `docs/bindings.md` "The Table"). The variants are the other ways of saying it that match.

| Phrase | Variants | Action | Default key |
|---|---|---|---|
| deploy landing gear | gear down, landing gear down | `spaceship_movement` / `v_deploy_landing_system` | none |
| retract landing gear | gear up, landing gear up | `spaceship_movement` / `v_retract_landing_system` | none |
| toggle landing gear | landing gear | `spaceship_movement` / `v_toggle_landing_system` | `n` |
| enable vtol | vtol on | `spaceship_movement` / `v_vtol_on` | none |
| disable vtol | vtol off | `spaceship_movement` / `v_vtol_off` | none |
| toggle vtol | vtol | `spaceship_movement` / `v_vtol_toggle` | `k` |
| request landing | request landing permission | `spaceship_movement` / `v_atc_request` | `lalt+n` |
| open the doors | open doors, open all doors | `spaceship_general` / `v_open_all_doors` | none |
| close the doors | close doors, close all doors | `spaceship_general` / `v_close_all_doors` | none |
| lock the doors | lock doors, lock all doors | `spaceship_general` / `v_lock_all_doors` | none |
| unlock the doors | unlock doors, unlock all doors | `spaceship_general` / `v_unlock_all_doors` | none |
| lights on | headlights on | `lights_controller` / `v_lights_on` | none |
| lights off | headlights off | `lights_controller` / `v_lights_off` | none |
| toggle lights | lights, headlights | `lights_controller` / `v_lights` | `l` |
| launch decoys | decoys, flares | `spaceship_defensive` / `v_weapon_countermeasure_decoy_launch` | `h` |
| all countermeasures | none | `spaceship_defensive` / `v_weapon_countermeasure_decoy_launch_panic` | none |
| deploy noise | noise, chaff | `spaceship_defensive` / `v_weapon_countermeasure_noise_launch` | `j` |
| eject | punch out | `seat_general` / `v_eject` | `ralt+y` |
| self destruct | initiate self destruct | `spaceship_general` / `v_self_destruct` | `backspace` |

- **The phrases for one state and their toggles are each their own action**, with no fallback from one to the other, so that a phrase never does the opposite of what it says. On 4.10 the phrases for one state need the player to bind their action once in the game: the settings window's Phrases page, and `mags voice check` for the developer, list every phrase whose action has no keyboard binding after the merge (`docs/bindings.md` "The Merge"), and the telemetry service takes none of them on 4.10. Mags answers "which commands need a key" from the same list, through the store's view `commands` (`docs/crew-member-query.md` "The Views"). Each takes the player's bindings while the game runs and the defaults while it does not, as `voice pick` does, and say which; each phrase is shown with its variants, the category and name the game's key-bindings screen shows, cleaned (GAME-13), and the action map and name. One code works the list out for all three (`PhraseList.Keys`, and `PhraseList.Unbound` from it, in `src/Backend/Mags/App/`). The page asks for it as it opens, and the background app sends it again when the bindings it was worked out from change, as the game starts or ends (`docs/app-pipe.md` "The Settings"); a binding changed in the game shows once the page is opened again, if not before. An empty category or name in the table is shown as the action's map or name. `voice check` exits 0 whether or not one is unbound, since it is advice. With the defaults, 11 of the 19 phrases are unbound.
- **The panic volley is "all countermeasures"**, decoys and noise at once, and no phrase for it says "decoys" (#433), so that "decoys" in any phrasing launches one volley of decoys. A mistaken launch costs one volley, a mistaken panic all of them.
- **The list is in the code**, as one table of phrase, variants and action, so that a test checks every action is in the bindings table, and every phrase and variant is unique once normalised ("Matching").
- **A phrase is added** only with its reason against the test above, in this document's table.
- **An action on foot may be a phrase** (#381), by the same test and as one action of the bindings table (GAME-15), so that the rule is the input's, not where the player stands. On foot the hands are usually free, so it still has to save a step the game makes hard. Two inputs never become one phrase: the player's own medpen, the consumables' radial and then a use, waits until the game binds it as one action. Its key may be bound to another action in the seat, so the first such phrase settles how the app knows the player is on foot before it presses.
- **The press is `Press.For` the action's activation mode** (`docs/bindings.md` "Press Types"): `v_self_destruct`'s `delayed_press_medium` gives a hold past its 0.5 s threshold, and the rest a tap or a press.
- **Cancelling a self-destruct is not a phrase**, since its action is the same one, and sent with no countdown running it would start one.

### Matching

The fixed phrases are matched in the app's code on the model's text (ADR 0013):

- **The prompt** given to `whisper.cpp` holds every phrase's words and the game's ship and place names a player is likely to say, so that the model spells them as the table does ("vtol", not "veto"). It is built from the phrase table, so that a new phrase is in it.
- **The prompt chosen adds the universe's places and ships after the app's own names** (`PhraseTable.PromptFor`): its planets, moons, cities and stations the starmap shows, in that order, and its stock ships by name, a place then a ship in turn, added while the prompt fits the 224 tokens the model keeps, counted in its own tokens, so that `whisper.cpp` never cuts the phrases at the prompt's start (`docs/voice-listening.md` "Measuring the Names Heard"). The app's own prompt is about 160 tokens. Of the candidates `voice measure-names` heard the same clips under, it heard the most names as spelt, with no command lost and a few hundredths of a second more from the clip to the text (#709). The others were chosen against for these reasons:
  - **The ships' makers** heard more makers but lost commands ("Toggle Vetol", "Lights oned", "De-brief"), so a maker said before a ship (#655) is still often heard as other words.
  - **The player's own ships and stops** heard their own ships better, but fewer names in all, and built from the ledger they would change with every session.
  - **The names before the phrases** heard the app's own names better but lost "debrief".
- **The names are every channel's universe's file's** (`PromptNameFiles` in `src/Backend/Mags/App/`), the same `voice measure-names` hears its universe candidate under, so that the app and the measure build the same prompt. A file that is missing or can't be read gives no name, so with none the prompt is the app's own (`PhraseTable.Prompt`). The files are read again only when one was added, changed or removed. When one fails to read, as under a passing lock just after a write, the names of the last read of every file stay, and the read is made again up to three times, half a second apart, so that a moment's failure takes no name away. A burst of the watcher's events is one read.
- **The prompt is built as voice loads**, after the model is loaded, since the cut counts its tokens, and **again when a universe's file is written**, by `game-data update` or the running app's update, as the folder's watcher or the update's end says, so that a new patch's names reach the prompt with no restart. A model already loaded takes the new names before the next clip, never during one, since `whisper.cpp`'s context is not thread-safe (`Recogniser.UseNames`). The names are the game's, none the player's, but the prompt is still never logged: the log says how many of the names it holds and its tokens (DATA-19).
- **Five short phrases are often heard with a sound added at their end** ("Ejector", "Cancelled."), under every prompt (#724).
- **The text is normalised**: lower-cased, its punctuation other than commas taken out, hyphens made spaces ("self-destruct" is "self destruct"), and runs of spaces made one.
- **It is split into parts** at each comma, " and ", " then " and " and then ", and a comma followed by one of them, so that one utterance may hold several commands (GAME-15).
- **Each part drops "please" and "now" at either end**, and must then equal a phrase or a variant word for word. There is no fuzzy matching, so that a near miss is never the wrong action. So "decoys now" launches decoys on the PC, with no call to the LLM (#433).
- **All or nothing**: when every part matches, the parts are the utterance's commands, in the order spoken. When any part matches nothing, the whole text is handed to the LLM (`docs/voice-llm.md` "The LLM"), since a part that is not a command may make the utterance a question ("what does deploy landing gear cost"). Whenever the LLM is not available, the player hears the clip `docs/voice-llm.md` "Offline" names.
- **At most three commands** are carried out from one utterance (GAME-17). Of more, the first three are carried out and the player hears the "too many" clip for the rest.
- **The confirmation phrases** ("Destructive Actions") and **the app's own phrases** (`docs/voice-callouts.md` "The App's Own Phrases") are matched the same way, but only as a whole utterance of their own.
- **A clip with no speech**, whose text is empty, only the model's noise markers (such as `[BLANK_AUDIO]`, or any text in square or round brackets or asterisks), or only what the model writes for silence ("you", "thank you", "thanks for watching" and "bye", alone or repeated), is dropped, and nothing is said. On silence and faint noise the model wrote "you", repeated; its no-speech probability did not tell such a clip from speech, so it is not used.
- **The code** is `PhraseTable` and `PhraseMatcher` in `Phrases/`, which give an `Utterance`: no speech, the commands, a whole phrase, or the unmatched text with its count of parts. The text is normalised once, in one pass, into the stack or a rented buffer, and its parts are split, trimmed and looked up as spans of it, through the tables' alternate lookups, so that a match makes no string of its own; a phrase's `Name` is made once. `Recogniser` runs the speech-to-text and the matching, and hands the utterance on to be carried out ("Carrying Out a Command").

## Carrying Out a Command

Each command is queued on the input queue (`InputQueue`, `docs/bindings.md` "Sending") on the dispatcher, in the order spoken, as one press of its action's binding and nothing more (GAME-15). The app adds no waits between the commands of an utterance; the queue sends them one after the other.

- **Through the telemetry service where it takes the action**, otherwise as scan codes from the player's bindings, as the queue does for every action. On 4.10 every action goes as scan codes.
- **The focus** (GAME-12): for scan codes, the queue checks before each step that puts a key down that the game's window is the foreground window, and lets every key go even when the focus moves part-way (`docs/bindings.md` "Focus"). A command whose check fails is not sent, and is not sent later either: the player hears the "no focus" clip, and says it again once the game has the focus. A command held back until the focus returns would act at a moment the player did not choose.
- **Not sent for another reason**: the action has no keyboard binding (the "not bound" clip; the Phrases page lists every phrase that would meet it, and the tray shows no problem for it, since the clip already says so at the moment it matters), its key can't be sent, or Windows refuses the input, as it does when the game runs as administrator and the app does not (the "refused" clip).
- **When one command of an utterance is not sent**, the commands after it are still sent, since each is its own (GAME-15), and the player hears the first reason.
- **Only on the player's command** (`CLAUDE.md` "Ground Rules"): nothing is sent but the commands of an utterance spoken while push-to-talk was held, and nothing is repeated without a new utterance (GAME-11, GAME-15).
- **A command reaches the game only while it runs**: with no game, the player hears the "no game" clip.
- **The press** is `Press.For` the action's activation mode, the player's or else the default ("The First List"). A hold mode gets a tap, since a command is one press and nothing holds it.
- **The code** is `CommandRunner` in `Commands/`, on the dispatcher, which takes each `Utterance` and replies with a `Reply`; and `GameCommands`, which queues a command's press and says whether it was sent or why not (`SendOutcome`, `docs/bindings.md` "Sending"). The app's own phrases (#144, #145) still do nothing but drop a command waiting. An unmatched utterance drops a command waiting too, and goes to `Answers` (`docs/voice-llm.md` "The LLM"), handed over by `BackgroundApp` off the dispatcher with its exchange's token. The actions the LLM chose come back through `CommandRunner.Chosen`, and are carried out as a matched utterance's commands are, unless the exchange ended first (`docs/voice-llm.md` "One Exchange"). Nothing is carried out from an utterance recognised once the app's exit has begun.

## Destructive Actions

An action is destructive when it can't be undone and costs the player their ship, their seat or their life: eject (`v_eject`), self-destruct (`v_self_destruct`), and, if they are ever phrases, emergency exit (`v_emergency_exit`) and force respawn (`force_respawn`). The phrase table marks each, and a test checks that these four are marked wherever they appear.

- **A destructive command is not sent at once.** The player hears its question clip ("Eject? Say confirm."), and the app waits for the confirmation (GAME-11).
- **The confirmation is "confirm"**, or "confirmed", spoken alone as a new push-to-talk utterance, recognised on the PC as a fixed phrase. It is never the LLM's judgement, and never part of the utterance that held the command, so that it is a second, deliberate act.
- **The time-out is 10 seconds** from the end of the question clip, time to press and say one word, and short enough that a confirmation can't be given for a moment that has passed. Once it passes, the command is dropped, and the player hears the "cancelled" clip.
- **The clip's end is the speaker's to tell**: the question's `ClipSaying` carries `Ended`, which the speaker calls once the clip is done with, true when its own samples began to play and then ended or were cut off by a press, so that a clip waiting behind another in the queue doesn't shorten the player's time. `CommandRunner` posts it to the dispatcher and sets the time-out from then. When a system sound stands in for a missing clip, the clip is dropped, or the speaker is off, `Ended` says it did not play, and the time-out runs from the question. Until `Ended` comes, the time-out is `QuestionWait` (30 s) and 10 s from the question, so that a confirmation is never open without end.
- **"Cancel"**, or any other utterance, drops the waiting command, and the player hears "cancelled". Any other utterance is then handled as itself, so that a "launch decoys" in that moment is not lost. The press before it does not drop it, since "confirm" is said in a press too.
- **The shutdown** drops the waiting command without a word, since nothing more is spoken.
- **With nothing waiting**, "confirm" is no command, and the player hears "Say again.", so that a confirmation never carries over to a later command.
- **One waits at a time**: a second destructive command replaces the first, with its own question and time-out.
- **In an utterance of several commands**, the others are carried out, and the destructive one waits for its confirmation.
- **The confirmed command goes through "Carrying Out a Command"** as any other, the focus check included, so that a confirmation given with the game in the background sends nothing.
- **The LLM's choice of a destructive action** is confirmed the same way (`docs/voice-llm-views.md` "The Game's Actions as Tools"), and only while its exchange has not ended: an action that arrives after the player has spoken again is dropped before it can ask, so that a "confirm" meant for one command never sends another (`docs/voice-llm.md` "One Exchange").
