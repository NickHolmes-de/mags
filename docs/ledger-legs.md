# Fuel and the Legs

The part of the ledger (`docs/ledger.md`) on the ship's fuel and the legs between its stops: the fuel kept at each stop, a stop and its name, how a leg is made, what spoils one, and the routes.

## The Ship's Fuel

Hydrogen and quantum, each a fraction of the tank, kept in the `at` of every record made while seated, and so at each departure, arrival and refill.

- **The kinds** are `FuelKind` in `Mags.Core`, beside the game-state layer, so that the ledger's legs and figures, the callouts and the reports share one type; a kind is text (`hydrogen`, `quantum`, `FuelKinds.Name`) only where it is written, in the report and the crew member's store. The callouts have lines for every kind (`Callouts.TripLines`), so that none is skipped.
- **Which ship**: a reading belongs to the ship the player is seated in, named by its class (`ship`). Two ships of one class are one ship in the reports, since the instance name that would tell them apart is not kept ("What Is Never Kept" in `docs/ledger.md`), and a player seldom keeps two of a class.
- **A departure and an arrival** are a `landing` record: `landed` turns false for a departure and true for an arrival. The flag must hold for 2 s before it counts, since `is_landed` flickers for one frame at touchdown (`docs/telemetry-stream.md` "Quirks seen"). The `landed` of the context is the flag as it has held, so it is left out for the first 2 s after the ship becomes known. The first value after the ship was unknown sets the state and writes no record, since sitting down in a landed ship arrives nowhere. A `landing` record has the time the flag turned, and is written once it has held, so that it can follow records made up to 2 s later. A stop without landing, such as a quantum arrival in space, is a `quantum` record with `arrived`, and when it ends a leg is "A Stop".
- **A refill** is a `fuel` record with `why` `refill`: while landed, a fuel reading rose by 0.02 or more in all, between readings made with the power on, and has not risen for 5 s. It has the time of the last rise and is written once the fuel has settled, so that its context holds the level after the refill and it can follow records made up to 5 s later. A reading that comes back as the power does is no refill. Each fuel is watched on its own, so a refill of both is two records. The debit for it is its own `balance` record. The recorder raises `Refilled` at each refill it confirms, so that the callouts count a refill by this rule and no other (`docs/voice-callouts.md` "Hydrogen at This Burn").
- **A reading is not always a reading.** A missing field is 0 in the stream, so:
  - a fuel the stream has not sent with a value above 0 since the player sat down is left out, not 0. On 4.10 the quantum fuel is never sent, so it is always left out;
  - a 0 while the ship's power is off is taken as no reading when derived, since the field may go missing with the power (#42). The raw 0 is still kept, with the power beside it, so that the rule can change.
- **The stop's name** is given in "A Stop's Name" under "The Legs".
- **In the code**, `LandingDebounce` holds the flag and `RefillWatch` each fuel's refill ("What the Recorder Takes From the Game" in `docs/ledger-recorder.md`).

## The Legs

A leg is travel from one stop to the next, with the fuel of each kind it used, so that the fuel a trip needs is known before it starts (`docs/brief.md` "The Ledger"). Legs are derived at each load from the raw events, like the runs, and never stored (DATA-10).

### A Stop

A stop is where the ship's travel pauses: it has an arrival and a departure, and the fuel at each.

- **A landed stop** runs from a `landing` record with `landed` true to the next with `landed` false, in the same session and ship.
- **A stop in space** runs from a `quantum` record with `arrived` to the next `quantum` record with `targeted`, when the ship stays: the next target comes 2 minutes or more after the arrival, with no landing between. So a contract done at its location without landing, as in the first recorded session (#15), is a stop.
- **A waypoint is no stop**: a quantum arrival left by a new target within 2 minutes, with no landing between, as in a jump made in two parts. The leg goes on through it.
- **An arrival left by landing**: a quantum arrival followed by a landing, before any new target, is no stop either. The leg goes on to the landing, so that a jump to a station and the approach to its pad are one leg and not two.
- **The fuel used while at a stop**, landed or in space, counts in no leg, so that a fight at a contract's location or a long wait on a pad doesn't swell the legs either side of it.
- **On 5.0** the same records mark the stops: a landing, or the quantum travel's arrival among the 5.0 states, which #45 is to confirm.

### A Stop's Name

- **On 4.10** the name is the `destination` in the context of the last `quantum` record with `arrived` before the stop's arrival, in the same session: the place the last jump arrived at. The arrival line names no place, so it is the destination of the target the jump was made to. The zones name no place (`docs/game-log-lines.md` "Zones"), and neither the `jurisdiction` (`UEE`) nor the session's `spawn` (`pu`) names a stop, so neither is used.
- **With no jump arrived** yet in the session, as for the first departure from the hangar the player joined in, or when the last jump's destination names no place, as on a build whose target lines name an entity ID the parser drops (`docs/game-log-travel.md` "Quantum Travel"), the stop is named by the route line's start, when there is one. That is the `start` of the first `quantum` record with `targeted` from the stop's arrival, or from the session's start for the stop the session began at, to the next stop's arrival. So it counts whether the player set the target on the pad or after take-off, and a stop reached in normal flight is named by the target set from it. Only the first target counts: a later one's start is where the ship was then.
  - **Only a city, a station or an outpost names a stop**, as the store finds the start ("Where the Player Is" in `docs/locations.md`). A target set in open space or near a planet gives a system, a planet or a Lagrange point. That says where the ship was, not where it stopped. A route from it would also split the routes from one hangar by where the target was set.
  - **With no store**, a start names no stop, since its kind is not known. So the legs a start names come and go with the store, as the routes' keys do ("Routes").
  - **No start that names a stop** leaves the stop with no name, as before.
- **A stop a jump named keeps that name**, even when a start names it too. Both are the same place where the store knows both. The jump's entity name is the one the routes have used.
- **Landings after one jump** share its name: two outposts reached in normal flight after a jump to their moon are one stop to 4.10 (#58). A start does not tell them apart, since no route line in the logs named an outpost.
- **On 5.0** the name is the `location` of the stop's arrival: its hierarchy from the system down to the station, city or outpost, without the hangar or pad, so that two pads at one station are one stop. Which level of the hierarchy that is waits on #45 and #51.
- **A name from the game** is compared as the game writes it, and cleaned of control characters before it is printed (GAME-13).
- **It is shown by the store of places**: on 4.10 a jump's name is an entity name of the game's object containers (`OOC_Stanton_1b_Aberdeen`, `LOC_RR_S2_L1`), and a start's is a display name (`Levski`), which the store finds by its name. So where it is shown, in the report and in the store's views, it is mapped to the name of the place the store says it stands for (`docs/locations.md` "Stops Named by the Store"). The record keeps the raw name (DATA-10), and the legs are derived from it; the routes are told apart by the stop's key, the place's key where the store knows the name ("Routes"), and a name no store knows is shown as it is kept.

### How a Leg Is Made

- **It opens** at a stop's departure: its time, its ship, and the fuel in the context of the departure's record (the `landing` record with `landed` false, or the `quantum` record with `targeted`).
- **It closes** at the next stop's arrival: the `landing` record with `landed` true, or the `quantum` record with `arrived` that turns out to be a stop. A leg's arrival in space is known only once the ship has stayed 2 minutes, so the leg is closed at the next load after that. A ship stays until the next target, or until the record that ends the leg ("What Spoils a Leg") or the ledger's last record, so an arrival 2 minutes or more before either is a stop, and the leg is not cut short. A leg with no arrival and nothing ending it yet is still in flight, and is in no figure.
- **Its fuel used**, for each kind, is the fuel at the departure less the fuel at the arrival, as a fraction of the tank. A kind with no reading at either end ("The Ship's Fuel") has no figure for that leg, so on 4.10 a leg has hydrogen only (#42). A fall under 0.02 or a rise under 0.02 is a reading's noise and counts as 0.
- **Its route** is the name of the stop it left and the name of the stop it reached ("Routes").
- **The code** is `LedgerLegs`, in `src/Backend/Mags.Ledger/`. A leg is the C# union `Leg(CountedLeg, SpoiledLeg)`, so that a leg that counts always has its ship and both stops' names, and a new kind of leg is a compile error until it is handled. Each case holds the ship, the two stops with their times and fuel, and the fuel used by kind; a `CountedLeg` holds the stops' names as its route, and a `SpoiledLeg` holds its reason, with no arrival for a leg cut short. The legs are derived from the records, which stay flat ("How the Format Changes" in `docs/ledger.md`). A stop's name from a start can come after the leg that left it, so the walk keeps each stop as it goes, and makes the legs once it is over. Whether a start names a stop is a function the caller passes, from the store of places (`StopNames.StartsThrough`, `docs/locations.md` "Stops Named by the Store"), since the ledger reads no store.

### What Spoils a Leg

A leg is spoiled when its figure would not be the fuel the trip takes. A spoiled leg is kept, with its reason, and left out of every figure, and the report counts the spoiled legs by reason, so that what was not counted is shown. None is split, since the records between a leg's ends hold no fuel reading that would split it truly. A leg with several reasons has the first in the table's order, so that it is counted once.

| Reason | When |
|---|---|
| Refilled on the way | A `fuel` record within the leg, or a fuel higher at the arrival than at the departure by 0.02 or more, as when another ship refuels it in flight |
| Cut short | No arrival: the leg is ended by `session.end`, `game.stop`, `app.stop`, `app.start` or `ship.called`, as after a crash, a death or a ship called to a pad. Such a leg has no arrival, so it is kept with its departure only |
| Not watched | A `telemetry` record with `down` within the leg, since a refill or a change of ship in the gap can't be seen |
| Ship changed | The ship's class at the arrival is not the class at the departure |
| As crew | The player's `role` is not `PILOT` at the departure or the arrival, since the ship is someone else's and its use is not the player's flying |
| Unnamed | Either stop has no name ("A Stop's Name"). Its fuel used is real, so it is listed in the report with no route, and still left out of the routes' figures |

Leaving the seat during a leg, and sitting down again in the same ship, spoils nothing, since only the fuel at the leg's ends is read.

### Routes

- **A route is its two stops, in order**: from the stop left to the stop reached. A leg and its return are two routes, since leaving a planet takes far more fuel than landing on one. The report shows a route's return beside it.
- **A route is its ends and nothing between**: a leg through a waypoint is the route from its start to its end, the same as the direct leg, so that one jump made in two parts counts with the rest.
- **A leg from a stop to itself**, as when the player takes off and lands again at one station, or flies between two pads a 4.10 name can't tell apart, is a route like any other.
- **By ship**: a route's figures are for one ship's class, since each class has its own tanks and drives.
- **By the stops' keys**: a route is told apart by its stops' keys, so that the player's one trip has one figure (#192). A stop's key is the key of the place the store of places says its raw name stands for, else the raw name itself, as for a beacon, a nav point, or any name with no store (`docs/locations.md` "Stops Named by the Store"). So two entity names the store maps to one place make one route, with the legs of both. The mapping is used only while the legs are worked out, and nothing of it is stored (DATA-10). A route is shown by its first leg's raw names, which the store names as the rest.
- **The store can change a route's figures**: after a patch's `game-data update`, a name the store newly maps, or maps to another place, joins or leaves a route, as the median changes when new legs come in.
