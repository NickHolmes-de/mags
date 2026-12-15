# Contracts and the Runs

The part of the ledger (`docs/ledger.md`) on contracts and the runs the entries are grouped into: a contract, the activities and the rules that make a run, a contract's faction, running costs, the question for an entry the rules can't place and its labels, and spending kept apart.

## A Contract

A contract is kept as it is taken and as it ends, with the faction that issued it wherever the game names it, so that its reward and costs can be credited to that faction.

| Field | What it holds | What it is for (DATA-3) |
|---|---|---|
| `state` | `taken`, `completed`, `failed`, `abandoned`, `ended` (an end of no known kind), `tracked` or `untracked` (5.0) | The run's start and end |
| `contract` | The contract's ID where the source gives one | Only to pair its records |
| `definition` | From the log: the contract's definition, such as `InterSec_Bounty_Nyx_Hard` | The giver and the difficulty, derived at load: aUEC per hour by faction (#44) and by difficulty |
| `definition_id` | From the log: the definition's ID | The faction's name from the universe's store ("A Contract's Faction") |
| `title` | From the stream (5.0): the contract's title, as the game names it | Pairing the stream's records |
| `issuer` | From the stream (5.0): the faction that issued it, as the game names it | The faction, where the store doesn't know the contract |
| `reward` | The reward in aUEC, where the source names it | The run's earning |
| `objectives` | On 5.0, the objectives done and their total | The run's progress |
| `source` | `log` or `telemetry` | Where it came from |

- **From `Game.log`**, on 4.10 and later, with `source` `log`. The log stays the source of contract records on 5.0, since it gives the contract's ID, how it ended and the moment of its reward, which 5.0's tracked contract doesn't, and it is read again from its start after a restart, which covers a gap the stream can't. The Star Citizen 5.0 milestone checks first that these lines are still in its log:
  - **A `taken` record** at the first `Contract Accepted` of a contract in the run of the game. The game announces held contracts again, several at one moment; an accept of a contract already taken in this run writes nothing. An accept outside a session writes nothing either, and the contract is taken at its next accept in one. The accepts that came several at one moment, within a second of each other with only contract lines between, go to the app's log as a count only (`Ledger: 3 contracts accepted at one moment.`), those announced again included, so that how often the game announces contracts again can be seen.
  - **An end record** at `<EndMission>`, with the state its `CompletionType` gives: `completed`, `failed`, `abandoned`, or `ended` for any other word. Only a contract's first end in a run of the game is written.
  - **A contract line doesn't release a held quantum target**, so that a marker between a target line and its route line leaves the target its start ("The Context" in `docs/ledger.md`).
  - **`definition` and `definition_id`** come from the objective marker, which came at or just before the accept. The recorder keeps them in memory for the run of the game, and writes them on each of the contract's records once known, so that a record written before the marker has neither.
  - **A line with no valid ID** writes nothing, since its records could not be paired.
  - **Never the title**: the log's title is the game's text, which can hold a person's name and no report uses, held by the parser only for 5.0's match, and the ledger's input doesn't carry it. Nor the comms line's organisation, missing at most accepts, the objectives, which no report uses, the offers (`Contract Shared`, `Contract Available`), or the handle and player ID the end and comms lines hold (DATA-4).
  - **Across a gap**: a contract that ended while the app was not watching is recorded from the log read again, without `at`. The unwatched entry that spans it stays in no run, and the report says how many contracts ended within it, so that the change is explained but no rate is worked out from it. The log gives no reward's amount (`docs/game-log-travel.md` "Contracts").
  - **The recorder's memory** of the run's contracts is forgotten when the game starts or stops, and rebuilt after a restart of the app from the lines it skips as already written ("Crashes and Gaps" in `docs/ledger.md`).
- **From the stream**, on 5.0: `actor.tracked_contract` gives the tracked contract only. A record is written when it appears (`tracked`), when its objectives done change, and when it goes (`untracked`). With no ID in the stream, its title and giver pair its records. The app looks for the fields `title`, `giver`, `objectives_done` and `objectives_total` by those names, which are not yet seen in a 5.0 stream (#45): a build that names them otherwise gives no `contract` record. The context's `contract` is the tracked contract's title and giver. A contract that goes with all its objectives done is taken as completed when derived.
- **The states** are `ContractStates` in the code.
- **Its key**: a contract's records are paired by its ID where the source gives one, else by its title and issuer. In the code that rule is `ContractKey`, and every place that pairs contracts goes through it. A cost from the stream, keyed by title, and a completion from the log, keyed by ID, would not pair. On 5.0 they are to be paired by matching the tracked contract's title to the log's accept in memory, so that the context names the contract by its ID and the title is never written; no match, or more than one, leaves the context's `contract` unset, so that a cost is never paired with the wrong contract. That is not built yet, since no 5.0 build has run.
- **The contracts on now** are `ContractsNow`'s, which follows the recorder's input as the recorder does, so that history and the state now come from one set of events (`docs/crew-member-store.md` "The Tables"). They are not derived from the ledger's records, since a question would need a load, the records are written in batches, and a contract the ledger left open in an earlier run may have ended unseen; nor held in the game-state layer, since a set of contracts is not a signal with fixed states.
- **An issuer** is kept as the game writes it. Nothing maps it to a faction of the app's own, so that a name the game changes is not lost.
- **With no issuer named**, a contract run's faction is unknown in the report ("A Contract's Faction", #44).

## The Runs

A run groups the entries of one activity, so that what it earned is set against what it cost. Runs are derived at each load, from the entries, the `contract` records and the labels, and never stored (DATA-10). Every watched entry has one place:

- **in a run**, as its earning or as one of its activity's costs;
- **a ship's running cost** ("Running Costs"), kept against the ship and counted against the run it falls in;
- **kept apart** ("Kept Apart"), as no activity's;
- **unplaced**, waiting for the player's answer ("The Question").

An unwatched entry has no place: it is shown as a change made while not recorded ("An Entry" in `docs/ledger.md`).

### The Activities

| Activity | Its earnings | Its costs | Its start | Its work ends |
|---|---|---|---|---|
| `contract` | The reward | A cost the contract asks for | Its first `taken` record, no earlier than its implied start; its `tracked` record (5.0); else implied | Its reward, or its `failed`, `abandoned` or `ended` record |
| `trade` | A sale | A purchase of cargo | Its first purchase | Its last sale |
| `mining` | A sale of ore | A purchase for mining, and the refinery's fee | On 5.0 the first record with `mode` mining; else implied | The refinery's fee, or with none its last sale |
| `salvage` | A sale of salvage | A purchase for salvage | On 5.0 the first record with `mode` salvage; else implied | Its last sale |

- **An implied start** is the later of the session's `session.in_game` and the end of the work of the run before it in that session, of any activity, in the session of the run's first entry. No source marks the start of mining or salvage, nor of a contract with no `contract` record, so their hours run from there. Work done in an earlier session than the run's first entry is not seen.
- **A contract's taking** from the log starts its run no earlier than its implied start in the session of its end: the later of the two, worked out from the run's first entry in that session, or with none there its end. So a contract taken mid-session starts at its taking, and one held across sessions, or idle while the player did other work, doesn't take their hours; its start is then marked implied. The load takes a contract's first `taken` record, so that the game's announcing it again is no new taking. An accept the game announces again for a contract the ledger never saw taken, as one taken while the app was not running, is its first `taken` record, and its rate is too high; the app's log counts the accepts that come several at one moment ("A Contract").
- **A `tracked` record** (5.0) starts its run at the last one at the run's first entry or before, as recorded, with no implied start against it.
- **The refinery's wait is not work**: a mining run's work ends at the refinery's fee, so that the hours the ore waits are not counted as mining.
- **A `mode` from 5.0** is taken as the game names it. Which of its values mean mining and salvage is #45's to confirm.

### How a Run Is Made

- **A contract** is a run of its own. With `contract` records, its earnings and costs are the entries the rules give that contract (paired by its ID, or by title and issuer). Without them, on 4.10, each reward ends a contract run, and a contract cost goes to the next reward's run in the same session.
- **Trade, mining and salvage** take their activity's entries in order, across sessions: a run takes costs, then earnings, and the first cost after an earning opens the next run of that activity. So a mining trip's costs go with the sale of its refined ore, sessions later. Runs of different activities can be at work at the same time.
- **A run is closed**, and counts in the measures, once it has an earning, or, for a contract, once it has ended. An earning that comes later, before the next run of its activity opens, joins it, and the figures follow at the next load.
- **An open run**, with costs and no earning yet, is shown with its costs so far and its age, and is in no measure.
- **The run's ship** is the ship the player piloted longest during its work ("Hours Flown" in `docs/ledger-measures.md`). A run with no piloting is under "no ship" in the report.
- **The code** is `LedgerEntries` (the entries) and `LedgerRuns` (their places and the runs), in `src/Backend/Mags.Ledger/`. A run holds its entries, its start (and whether it is implied), the end of its work and whether it is closed. Its ship, its hours and the running costs counted against it are the measures' ("The Measures" in `docs/ledger-measures.md`, "Running Costs").
- **A contract's costs** that name a contract in their context go to that contract's reward, and those that name none to the next reward of the session. A contract that ended with no reward takes its own costs and is closed by its `failed`, `abandoned` or `ended` record, and what no reward or end has taken is an open run.
- **The start from a `mode`** (5.0) is not used while the recorder writes no `mode` (#51), so every start of mining and salvage is implied.

### How an Entry Is Placed

Each watched entry is placed by the first of these that applies:

1. A label for this entry ("The Question").
2. The rules ("The Rules").
3. A label for its kind.
4. Otherwise it is unplaced.

A label for one entry comes first, so that the player can place an entry the rules or its kind would put elsewhere. The rules come before a label for a kind, so that a broad answer never overrides what the data shows.

- **The code**: an entry's place is the C# union `Placement(InRun, RunningCostOf, KeptApart, NotPlaced)`, one case for each place in "The Runs", each holding the entry and only its own fields: an entry in a run its activity, its part and its contract, a running cost its kind and its ship. The activity, the part and the kind are typed in memory (`RunActivity`, `RunPart`, `RunningCostKind`): closed classes whose every value carries the name the ledger's JSON and the reports write, so that no switch maps a value to its text, and a run's costs are the parts that are costs (`RunPart.IsCost`), not every part but its earning. The text is read where a label's JSON becomes a type, and written only where the report and the crew member's store give it. `LedgerRuns` sorts the placed entries with a switch over the union, so that a new place is a compile error until it is handled, and the run set's lists are typed by their case. The places are derived from the records, which stay flat ("How the Format Changes" in `docs/ledger.md`).

### The Rules

The rules place only what the context shows. They are built from the first recorded session (#15). Everything else is the player's to answer.

| Rule | Places | As |
|---|---|---|
| A credit while seated as `PILOT`, not landed | The entry | A contract's reward. On 4.10 the reward came in flight, and nothing else pays in flight |
| A debit while seated as `PILOT`, landed, inside an armistice zone | The entry | A running cost of that ship. Its kind is fuel when `mode` is refuel (5.0), and otherwise unknown (#43) |
| A credit within 10 s after a contract's `completed` record, or after it goes `untracked` with all its objectives done (5.0) | The entry | That contract's reward, ahead of the first rule |
| A debit beside a `claim` record ("The Claim's Debit") | The entry | A running cost of kind `claim`, of the ship the claim is for, ahead of the second rule |


- **Two contracts ending together**: each credit goes to the completion it follows most closely that has no reward yet, so one credit to each, since a reward came within a second of its end. A contract left without a credit has no reward, and its completion closes its run as a failure does; so a contract that paid nothing doesn't take the credit of one that ended after it.
- **A reward in two credits**: once every completion within the window has its reward, a credit goes to the closest, and joins its run when it came within 10 s of that run's last credit.
- **One contract completed twice**, as `completed` and as `untracked` with all its objectives done on 5.0: the completions of one key within 10 s of each other take one credit between them.
- **Across a gap**: a contract that ended in a gap of its session, between the app's stop and its start again, was recorded from the log read again, and is in no run: its end pairs no credit and closes no run. The costs that name it stay an open run. The report says how many contracts ended within the unwatched entries ("1 contract ended within them, and is in no run either."), so that the change is explained, but no rate is worked out from it (`LedgerRunSet.EndedUnwatched`).

### The Claim's Debit

The debit a claim took is a running cost of kind `claim` of the ship the claim is for, placed by the rules ("The Rules"). The debit is `LedgerPurchases.ClaimDebits`', the ship `LedgerLosses.Claims`', and `LedgerRuns.Derive` keeps each claim with its loss and its debit in the run set's `Claims`, which "What a Loss Cost" in `docs/ledger-measures.md` reads.

- **Beside it**: the first watched debit of the same session from 5 s before the `claim` record to 30 s after it, that no other claim took, since the record's time is the server's answer and the fee may be charged as the request goes. Claims are paired in time order, and before purchases, so that a debit a claim took is never a purchase's price (`docs/ledger.md` "A Purchase's Price"). A claim with no debit beside it has no fee, and places nothing.
- **The ship it is for**: the ship of the last `ship.lost` record before it, or at its time, in the same session that no earlier claim took, whether or not that claim had a fee; with none, or a loss that named no ship, "no ship". The log names no ship in a claim, so a claim for a ship lost in another session, or while the app was not running, is of "no ship", and one made while a loss of this session is still unclaimed goes to that loss, since nothing tells the two apart (#548).
- **Only the claim's own debit**: a fee to expedite the claim, paid later, is not marked, and is placed as any debit is.

## A Contract's Faction

A contract run's faction is worked out at each load, never written, by this order (`LedgerRun.Faction`), so that the whole history takes the archive's names as soon as a store holds the contracts, and each faction keeps one spelling across 4.10 and 5.0. The archive's name comes first, since the definition's first part is a short form that one faction can spell two ways (`BountyHuntersGuild`, `BountyHunterGuild` on the comms line), and the stream's spelling is not known until 5.0:

1. **The universe's store's**: the display name of the faction of the contract's handler, found by the run's `definition_id`, or for a run with none by its `definition`'s name where that stands for one contract in the store. The ID is the key, since a definition's name is not unique (15 names of 4.10's stand for two contracts each), and a name that stands for two contracts gives no faction from the store. A contract the store knows whose handler names no faction gives none either.
2. **The `issuer`** of its `contract` records, where a source names one (5.0's stream).
3. **The giver**, derived from its definition's first part (below).

- **Which store**: the store of the channel the run's records name in their `game`, then the other channels' stores in the order the report reads them (LIVE's first, then by channel), the first that knows the contract. A store built from another build still answers, since the ID is the game's own key, and a definition the build has dropped is simply not found; the places' check that a store's build matches the game's, and the tray's note when it doesn't, are the reminder to rebuild it.
- **The ledger's load reads the stores' files itself** (`ContractFactionFiles` in `App`, through `UniverseFile.ReadContracts`), not the crew member's store, so that the report, `history` and the debriefs name the same faction whether voice is on or not. The background app reads them again only when a file is added, changed or removed, and `history` is built again then. A file that can't be read names no faction, and with no SQLite none does.
- **The difficulty** groups the report's aUEC per hour beside the faction ("aUEC per Hour" in `docs/ledger-measures.md`), and is `difficulty` in `runs` and `open_runs` (`docs/crew-member-query.md` "The Views").

- **The giver and the difficulty** are derived at each load from the run's `definition`, never written, so that a better rule recomputes the whole history (`ContractDefinition`): the giver is its first part (`InterSec` of `InterSec_Bounty_Nyx_Hard`), and the difficulty the last of its other parts that is one of `VeryEasy`, `Easy`, `Medium`, `Hard`, `VeryHard` and `Super`, as the game spells them, else unknown. The giver is a short form and may be a person's name (`Vaughn`), shown as the game writes it. A run's `definition` and `definition_id` are the first its records hold.
- **With neither**, as for a contract run with no `contract` record (#44), its faction is unknown. The report shows such runs as "faction unknown", in the by-faction figures as a row of their own. They count in the activity's and the ship's figures as any other run.
- **The player is not asked** for a contract's faction, so that labelling stays to one answer per kind of entry and every faction shown is the game's own name (#50). A faction from a later source fills the history then, since the reward and its context are kept.

## Running Costs

What it costs to refuel, rearm, repair and claim a ship: fuel, ammunition, repair and claim, its kinds.

- **Told apart** from other spending by the rules ("The Rules") or by the player's label. Only the rules give the kind `claim` ("The Claim's Debit"), so a label's `cost` never names it. On 4.10 the kind is not in the data (#43), so a running cost placed by the rules has the kind unknown until the player names it ("The Question"). The report shows unknown as a kind of its own.
- **Kept against the ship** in its context, but a claim against the ship it is for ("The Claim's Debit"). A running cost paid on foot goes to the last ship the player piloted in that session, and with none to "no ship".
- **Counted against the run it falls in**, so that a run's profit is net of what it cost the ship:
  - the runs at work at its time, shared equally between them when there are several, as time two runs share is ("A Run's Hours" in `docs/ledger-measures.md`, #49). The shares are whole aUEC: each run takes the whole part of the equal share, and the aUEC left over go one each to the first runs in time order, so that 100 aUEC over three runs is 34, 33 and 33, the shares add back to the cost exactly, and the split is the same at every load (`LedgerMeasures.Share`);
  - else the run whose work ended last, when the cost is paid at the first stop after that end: while landed at the next landing, before the next departure, in the same session. So the rearm and refuel at the return from a contract count against it, as in the first recorded session (#15);
  - else it falls between runs: it is kept against the ship only, and shown in the report as running costs outside runs.

## The Question

An entry the rules can't place is asked about on the report window's unplaced entries' page (`docs/report-window.md` "Labelling the Unplaced Entries"), and by `mags label` for the developer (`docs/app-commands.md` "The Console Commands"), once for each kind of entry. Both write through one table of answers (`LabelChoiceAnswers`). The answer is a `label` record, which the loader applies as a rule.

- **A kind of entry** is the entries alike in these fields of their context: credit or debit, `seat`, `role`, `landed`, `armistice`, `monitored`, and on 5.0 `mode`. A field left out is part of the kind as unknown. The ship, the amount, the time and the place's names are not, so that one answer covers a kind wherever and in whichever ship it comes.
- **What is asked**: the kinds with unplaced entries, the one with the most first. For each, the kind in words ("a debit, on foot, inside an armistice zone"), and its entries, each with its local time, its amount, the ship and the stop's name ("The Ship's Fuel" in `docs/ledger-legs.md`). Text from the game is cleaned of control characters before it is printed (GAME-13).
- **First: are these all one thing?** Yes gives one answer for the kind. No asks about each entry in turn (on the page, the box "These are not all one thing" gives each entry its own answers), and each answer is for that entry only, so that a kind that mixes things, such as a cargo purchase and a suit of armour bought at one terminal on 4.10, is not given one answer. A kind answered entry by entry is asked about again when a new entry of it comes.
- **The answers**, for a credit: the earning of an activity, or income kept apart. For a debit: a cost of an activity, the refinery's fee for mining, a running cost with its kind (fuel, ammunition, repair or unknown), or spending kept apart. Skipping leaves the entries unplaced.
- **Then the running costs of unknown kind**, after the unplaced entries: by stop, each charge in turn, answered for that entry only, since the charges at a stop are one kind to the context (#43). These may be skipped, and stay unknown.
- **The newest answer wins**: a later label for the same kind or the same entry, further down the file, replaces the earlier one. So the player changes an answer by answering again, and nothing is rewritten (DATA-10).
- **It applies to the past and the future alike**, since the runs are derived at each load: a label for a kind places every entry of that kind, recorded before it and after.

### A Label

A `label` record holds one answer. It has no `game`, `session` or `at`, since it comes from the player and not from the game. Its own fields:

| Field | What it holds |
|---|---|
| `for` | `kind` or `entry` |
| `entry` | For `entry`: the entry's time, the `time` of its later `balance` record |
| `amount` | For `entry`: the entry's amount, so that a label is never applied to another entry |
| `match` | For `kind`: the kind's fields as the entries' context has them, `credit` true or false, and each field left out where it is unknown |
| `place` | `run`, `running` or `apart` |
| `activity` | For `run`: `contract`, `trade`, `mining` or `salvage` |
| `part` | For `run`: `earning`, `cost`, or for mining `refining` |
| `cost` | For `running`: `fuel`, `ammunition`, `repair` or `unknown` |

A made-up label for a kind:

```json
{"kind":"label","format":1,"time":"2026-01-02T18:00:00.000Z","for":"kind","match":{"credit":true,"seat":"WALKING","armistice":"inside","monitored":"inside"},"place":"run","activity":"trade","part":"earning"}
```

- **Made in the ledger's code**, not the command's or the window's: `LedgerRecord.Label` builds the record from the player's answer and the entry or kind, with its time to the millisecond in UTC (`LedgerRecord.ToLedgerTime`, the same the recorder uses). `LedgerStops` groups the running costs of unknown kind into the stops they were charged at, for the command to ask about stop by stop: a charge is of the stop before it when both are of one session and one ship, at most ten minutes apart.
- **The kind's fields are fixed by the label's format**: a label of format 1 matches on the fields above. A field added to the kind gives `label` its next format, so that an older label still matches the entries it was given for.
- **A label for an entry no load finds**, by its time and amount, is not applied, and the report counts it.

## Kept Apart

Spending that is no activity's cost, such as buying armour, and income that is no activity's earning, such as money from another player. An entry is kept apart only by the player's label, since nothing in the context says so.

- **It is in no run** and no per-hour figure, and is no running cost.
- **The report shows its totals**, spent and received, over the same periods as the running costs ("Running Costs Over Time" in `docs/ledger-measures.md`).
