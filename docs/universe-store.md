# The Universe's Store

The part of the crew member's store (`docs/crew-member-store.md`) that holds the game's own data: the `universe` schema, kept as one database file for each channel, which the extraction builds from the player's own `Data.p4k` once per patch and the app reads whole into memory (`docs/crew-member-store.md` "The Tables", `docs/locations.md` "The Store"). A database file, not JSON, since the universe is about ten times the places' data, which would be parsed and inserted at each load of a store that doesn't change between patches; a database file is read into memory as it is.

The extraction writes the file, with the places, the ships, the items, the blueprints, the contracts and the mining in it, and the app reads its places from it and copies every table into memory. The views over the tables are `docs/crew-member-query.md` "The Views". UEX's prices and shops are a second file (`docs/security/cloud-services.md` "The Price Download").

## The Universe's File

### The File

- **One file per channel**: `%LOCALAPPDATA%\Mags\universe\<CHANNEL>.db`, since LIVE and PTU differ. The channel is upper case (`docs/app-files.md` "Where Its Files Live").
- **A SQLite database** of the format SQLite writes by default, rollback journal and 4,096-byte pages, so that the copy in memory reads it as it is (`SqliteConnection.Deserialize`, given the schema to deserialize into).
- **Never committed, never shipped**, and with no personal data: it holds only the game's data (`docs/brief.md` "Decided"). The tests build made-up files (DEV-7).
- **No JSON store is left**: the update deletes the channel's `places\<CHANNEL>.json`, the store the app read before the file, once it has written the file, and the `places\` folder once it is empty, so that no stale store is left in the player's folder.

### Its Header

- **A table of its own, `header`**, with one row: the file's format, its channel, and the build's branch, version and number (`RequestedP4ChangeNum`, the number `Game.log` names), and when it was built. It is the file's, not the store's: it is defined beside the file's code (`UniverseFile`) rather than in `StoreTables`, never copied into the `universe` database, and no view reads it.
- **The format** (`UniverseFile`'s constant) rises with every change to the file's tables or columns. So a file an older app wrote, or one an older update left, is refused, and the tray asks for the update once.
- **Read first and alone**: on a connection with `trusted_schema` off, `sqlite_schema` must say `header` is a table, and then `SELECT format FROM header` runs, before any other table is read. So a view or trigger a file holds never runs, the header's included; every other table the app reads is checked the same way. Another format is refused: the log says the file's format and the app's, and the tray says "Game data: update needed" (`docs/locations.md` "Knowing When to Update").
- **Refused too**, and counted as no file, so that the views hold no place: a file that is not SQLite, one without the header, with a header that is no table or with no row in it or more than one, one that fails `PRAGMA quick_check`, and one whose tables lack a column the app reads. The log names SQLite's extended error code alone, so that nothing of the file's content reaches it.
- **The one check of staleness** is the header's build against the build `Game.log` named, false while that is not known: `UniverseFile.Stale`, which `game-data status` and `PlacesStatus` both use. `game-data status` takes only the reader's first step, the header and its format, and reads no other table.
- **The code** is `UniverseFile` in the executable's `App`, one read for the app's load and every other reader. Every refusal is an `InvalidDataException`.

### How the Extraction Writes It

- **The command** runs the extraction, `GameDataExtraction` in `Mags.GameData`'s `Extraction/`: one pass over the archive's directory, with the DataForge database and `global.ini` read once, then each table's extraction into a `GameDataResult`. The ships and the items read each item's record once, through one `ItemReader`. The places give the contracts and the mining the places' keys, so that an area or a provider's place is only a place the file has. The blueprints, the contracts and the mining read their records through one `RecordWalk` each, which counts what is left out by "The Rules for Every Table". It writes the file with SQLite from its own process, through `SqliteLibrary` as the app does (ADR 0031). A DLL that is missing or fails its check ends the command with its one line and exit 1, and the file stays as it was.
- **Through a temporary file**: `universe\<CHANNEL>.db.<random>.tmp`, opened new, with `journal_mode = OFF` (a failure deletes the whole file, so no journal is needed) and `synchronous = FULL`. The header and every table are written in one transaction, the connection is closed, and the file is moved over the old one. A crash leaves the old file or the new, never half of either, and the app's watcher, which watches `*.db`, never sees the temporary file. A temporary file a killed command left behind is deleted by the next update before it writes, so that none piles up.
- **The tables are created from the app's own definitions**: each table of the `universe` schema in `StoreTables`, by its `Create` statement, so that the file and the database in memory can't drift apart.
- **The name**: `game-data update` and `game-data status` (`GameDataCommand`), so that the name says what the command reads and builds now that the file holds more than the places (#486), and the tray's notes say "Game data" (`docs/locations.md` "Knowing When to Update"). The folder, the schema and the code stay `universe`, which the player seldom sees.
- **Its line, exit codes and folder** are as `docs/locations.md` "The Command" gives them. The line also gives each table's rows written and each count of what "The Rules for Every Table" leaves out, each count only when it is not 0, naming no record.

### The Places in It

The file holds the places' tables (`places`, `place_services`, `place_positions` and `place_entities` in `StoreTables`), with what `PlaceIndex` needs to be built again from them. The command writes them from the extraction, and the app copies them into memory as it loads the file.

- **The views read only some of them**: `places` and `place_services` feed the `places` view; `place_positions` and `place_entities` are read by `PlaceIndex` alone. The places' own key, `record`, is in `places` alone, and the views and the allow-list read none of `record`, `shown` or `place_entities` (`docs/crew-member-query.md` "The Views").
- **A service the app doesn't know** is counted in the command's line and not written, so that no query reaches it. A description is written as the view sends it: each sentence holding a digit left out, null when nothing is left.
- **One mapping each way**, `PlacesAdapter` in the executable's `App`: `Rows` to the tables, for the file and `measure-llm`'s made-up store, and `Store` back to a `PlaceStore`. A place written and read back is the place, but for what the file leaves out on purpose: a service the app doesn't know, a parent the store lacks, and a description's sentences that hold a digit.
- **The projects keep their layers** (`docs/app-wiring.md` "The Projects"): `Mags.Places` holds no file and `PlaceStore` no format, since the format is the file's; `Mags.GameData` holds no SQLite, so that the archive code and the database code stay apart; and the file's code is in the executable's `App`, where `ShipsAdapter`, `ItemsAdapter`, `BlueprintsAdapter` and `ContractsAdapter` map the extraction's records to their tables for the write. Nothing maps them back, since the app only copies the file's tables.
- **A read of the places reads only the places' tables** (`PlacesAdapter.Tables`), so that the report reads none of the ships.

### How the App Reads It

- **Read whole and left closed**: the file's bytes are read whole, shared for read, write and delete, and the file is left closed, so that no handle of the app's stops an update from replacing it, and a query never reads a file half written. Opened in place it would save its size in memory, but on Windows an open file can't be replaced. `sqlite3_deserialize` gives a connection a database of its own, which another connection can't attach by name. So the bytes are deserialized into a database attached to the `universe` writer's connection for the load, read, copied into the `universe` database the queries attach, and detached, which frees them.
- **In order**, on the dispatcher (`PlacesStatus`, through `CrewStore.LoadUniverse` and `UniverseFile.Load`):
  1. the header, checked as a table, and its format, then `PRAGMA quick_check`, each refusing as "Its Header" says
  2. the places' tables, into a `PlaceStore` and its `PlaceIndex`
  3. each table of the `universe` schema in `StoreTables`, checked as a table with every column the copy reads, then copied by its named columns (`INSERT INTO main.t (…) SELECT … FROM file.t`) in one write transaction, as `CrewStore.Write` replaces a schema's tables, so that a query sees the old places or the new, never between.
  A file's table is read only if `sqlite_schema` says it is a table, with `trusted_schema` off, so that a view or trigger a file holds never runs, and only the app's own definitions are ever in the `universe` database.
- **The store is opened first**, then the file loaded into it, then `history` built. Without the store, as when SQLite fails to open it, the file is read on a connection of its own, so that the stops are still named; without SQLite at all, no file is read.
- **Read again** when the file's last-write time changes, at a game start, and when the last read failed (`docs/locations.md` "The Store"). A refused file, or none, empties the places' tables and gives no index.
- **One reader for every process**: the same read, on a connection of its own opened in memory, gives `game-data status` the header alone (its first step), and `mags report` every channel's places, LIVE's first and then by channel, each read once and closed, since the ledger holds every channel's play and a stop is named by the first file that knows it (`docs/locations.md` "Stops Named by the Store"). The speech model's prompt takes every channel's places and ships the same way, off the dispatcher, as voice loads and when a file changes (`PromptNameFiles`, `docs/voice-commands.md` "Matching"). A file that can't be read, or no SQLite, leaves the stops named as the ledger keeps them.
- **`PlacesStatus`** keeps its state and its notes (`PlacesState`), from the header. `charts_dated` reads it.
- **`distance_km`** takes the positions from the `PlaceIndex`, built from the same file in the same read, so that `PlaceFunctions` holds no connection of its own.
- **`StoreFill`** never writes the places: the load is the write. `history` is still built again when the places change, since the stops' names and keys come from them.

### Its Memory

- **Its size**: on LIVE 4.10 the file is 3.6 MB, the contracts' tables the largest share after the items', and the ships' and factions' texts about 70 KB of it. A file over 5 MB is filed as a limitation, so that the choice of what to keep is made again from the measure.
- **Held once while the app runs**: the `universe` database in memory, at about the file's size, beside the `PlaceIndex`'s objects.
- **For a moment at each load**, about three times the file's size: the bytes read, SQLite's copy of them, and the database in memory. A load while the app runs, after an update, holds the old tables too until the copy commits, about four times. All but the new tables are freed once the copy is done.
- **What `measure.ps1` sees**: the file is loaded as the app starts, so the working set it samples holds it. The app logs one line at each load, `Loaded the game's data for LIVE: 332 KB in <t> ms`: the channel, the file's size in KB and the load's time in milliseconds, with no place, so that a file that grows shows in the log.

The tests are `UniverseFileTests` (the file's round trip, its header and each refusal), `PlacesStatusTests` (the app's load), `GameDataCommandTests` (the command's line), and each extraction's own (`ShipsExtractionTests`, `ItemsExtractionTests`, `BlueprintsExtractionTests`, `ContractsExtractionTests`, `MiningExtractionTests`, `PlacesExtractionTests`, and `VerseTextTests` for the ships' and factions' texts), each over made-up files and databases (DEV-7).

## The Tables

The tables of the game's own data beside the places, each a table of the `universe` schema in `StoreTables`, which gives its columns, so that the file and the database in memory hold the same ("How the Extraction Writes It"). Where a fact is in the archive is the extraction's code, and what the archive holds besides is `docs/game-data.md`; the views over the tables are `docs/crew-member-query.md` "The Views".

### The Rules for Every Table

- **The keys are the game's own** (`docs/crew-member-store.md` "The Tables"), as text of the kind `Word`, as `places.record` is: a ship's class (`ANVL_Asgard`, the record's name without its struct, as the stream and the purchase line give it), an item's, a blueprint's, a pool's, a resource's, a rock's, a faction's, a ladder's and a standing's record name, a contract's ID, and a place's record. A display name is a column, never a key. The views join on the keys and show none. A table's own key column is named for what it holds (`items.item`, `blueprints.blueprint`), as the columns that join to it are, so that a join reads `recipe_parts.blueprint = blueprints.blueprint`; `places.record` and `contracts.id` keep their names.
- **A name** is the `global.ini` text of its key, of the kind `Name`, null where the key has no text or only a placeholder.
- **A figure has its unit in its name**, the same ending a computed column is rounded by (`QueryViews.Endings`, each a `StoreUnit` with its rounding in `StoreQueryTool`), so that a figure a query works out from a column, such as a difference, is rounded as the column is. A table that first writes a figure of a new unit adds its ending there. A recipe's SCU keeps two decimal places, so that its 0.04 SCU is said.
- **A figure is null** where the record has none, such as a ground vehicle's quantum drive.
- **The game's text about a ship or a faction** (`description`, of the kind `Description`) is kept as a place's description is (`docs/locations.md` "What Is Kept"): cleaned, each line split into sentences on its own so that a line with no stop never joins the next, then without each sentence with a digit in any word but the ship's own name's, so that "the 400i" keeps its sentence and no figure reaches the LLM from it, then capped at 300 characters, and null when nothing is left (`VerseText`). The sentences go before the cap, so that a text cut short loses no more than it must. No template rule is needed, since a ship's copies share its text on purpose and a faction's is its own.
- **Nothing a view works out is text** (`docs/crew-member-query.md` "The Query"). So every `yes` or `no` a view shows is a table's column, and where a view would name one of two things it shows both columns, one of them null.
- **A single-precision figure** is taken as its shortest decimal, so that 58.8 is not 58.799999. A capacity or a resource is read in whichever of the game's units it is given (standard, centi- or micro-units, power segments).
- **What is left out is counted**: a reference to a record the database lacks or none where one is needed, a loadout in an encrypted file (GAME-18, `docs/game-data.md` "What Is Not There"), a place the places' table lacks, and a record the extraction can't read, since a patch removed a field it reads or changed its type. A record it can't read is left out alone (`RecordWalk.TryRead`), so that the places and the other tables are still written. The command's line gives each count and names none.

### Ships

`ships` and `ship_loadouts`, by `ShipsExtraction` (#478), with the sums of the components' stats (#479).

- **Which records**: the vehicle records (those with `VehicleComponentParams`) whose name key has text and whose class holds none of `ShipsExtraction.DroppedParts` between its underscores, compared without case: AI crews, templates, wrecks, displays, test copies, the copies missions use, and records that are no ship. Event paints, colours and the collector and executive editions are kept, since a player may own one and the game sends its class. A class the game sends for a dropped copy finds no ship, which is said as not known.
- **`ship`** is the class as the ledger speaks it (`SpokenText.ShipName`, "Asgard"), so that a view joins it to `now`'s and `runs`' `ship` exactly.
- **`stock`**: no field marks the record a player owns, so of the kept records with one name, the one whose record name is shortest, and of those the first in ordinal order, is `yes`, so that one is chosen and always the same (`docs/crew-member-store.md` "The Tables").
- **The names whose records disagree**: the command's line counts the names whose kept records differ on any figure of `ships`, naming none, so that a stock rule that picks wrongly shows. On LIVE 4.10 seven do: the Constellation Taurus's `_GS` record, the five PYAM Exec editions' `_Military` and `_Stealth` records, and the Zeus Mk II CL's `_Collector_Indust` record.
- **The sums are the extraction's**, not a view's: the cargo and the tanks must be summed there, since the grids' sizes are not kept, and one rule for every figure of a ship keeps "the Asgard's shields" one plain column. Each sum is over the flattened stock loadout, nested loadouts included, at the default quality. On LIVE 4.10 they match the published figures: the Asgard's 180 SCU of cargo, the Cutlass Black's 46, the Polaris's 576 and the Prospector's ore hold of 32. An ore hold is the `Container` items that hold `InertMaterials`, not a cargo grid. The quantum drive's speed is the first drive of its loadout's, since a ship flies on one.
- **The flattening**: each entry names its item by `entityClassReference`, or by `entityClassName` where the reference names none or a record the database lacks; an entry's own nested `loadout` stands in for its item's default loadout. An item already on the path that led to it is kept but its loadout not followed again, and a loadout nests at most 16 deep, so that a loadout that names its own item is read once. What is left out is counted in each kept ship's flattened loadout, so an item's own loadout shared by several ships counts once for each.
- **`description`** is the ship's own text (`docs/game-data.md` "Ships") without its `Manufacturer:` and `Focus:` lines, since the maker and the role are columns of their own, kept by the rule above. On LIVE 4.10, 303 of the 314 kept ships have one, 276 of the 281 stock records, about 210 characters each. The five stock records without one hold a digit in every sentence but their name, such as the Cyclone TR's "Size 1 weapon". The briefing sends the text of the ship the player sits in (`docs/voice-llm-briefing.md` "Where and the Ship").
- **`ship_loadouts`** holds a row for each filled port of a kept ship's flattened stock loadout whose item is a component type `components` keeps, a ship's gun or a missile. Not the whole loadout, which is mostly mounts, screens and seats, which no scenario asks about; and no port's name, since what a port takes is not readable (GAME-18) and the scenarios ask what a ship carries, not where.

### Items and Components

`items` and `components`, by `ItemsExtraction` (#479).

- **Which items**: every item a player can hold, 11,344 of the 26,901 on LIVE 4.10: an item record (`SAttachableComponentParams`, no vehicle) with a name, and shown in a shop (`SCItemPurchasableParams`), made by a blueprint, or in a kept ship's flattened stock loadout. Not only the components, since what the player holds, a purchase line and a blueprint's item are armour, weapons and the rest too. Not every record, since doors, fixed parts and placeholders, which no player holds, would double it.
- **`grade`** is a component's `A` to `D` from `AttachDef.Grade` 1 to 4: the field, never the description's text (`docs/game-data.md` "Items and Components"). Null for any other item, since the game gives every item grade 1 unless set.
- **`class`** is the description's `Class:` line, compared without case, null where it has none or another.
- **`components`** holds the ship components `items` keeps of the types `PowerPlant`, `Shield`, `Cooler`, `QuantumDrive`, `JumpDrive`, `Radar`, `FuelTank` and `QuantumFuelTank`, with their stats from the `Online` state, each null where it doesn't apply.
- **An item record the extraction can't read** is counted only where a shop, a blueprint or a stock loadout names it, so that a door a patch changed is not counted. A ship whose stock loadout holds one keeps its row, without that item in its sums or `ship_loadouts`.
- **Left out**: heat and a quantum drive's fuel use (#376), a shield's resistances and absorptions, which no scenario asks for, and a radar's figures, which were not probed (`docs/game-data.md` "A Component's Stats").

### Blueprints

`blueprints`, `recipe_parts`, `resources` and `blueprint_pools`, by `BlueprintsExtraction` (#480).

- **Which blueprints**: each `CraftingBlueprintRecord` whose process is `CraftingProcess_Creation` and names an item the database holds. The items a blueprint makes are kept among `items`, since `BlueprintsExtraction` gives `ItemsExtraction` the set of them.
- **A recipe** is the first tier's: its `craftTime` in minutes, and its tree of costs flattened into `recipe_parts`, a row for each material, a resource or an item. A slot's name is its select's display name, and a select with none gives the nearest name above it. `pick_count` is null where every option is taken, and where a select takes fewer of its options than it has, the nearest such select's `count`, so that "any two of three" is said.
- **`default_blueprint`** is `yes` for those `CraftingGlobalParams.defaultBlueprintSelection` names that make an item; not `default`, which SQL reserves.
- **`resources`** holds every `ResourceType`, so that the rocks find theirs, with `refined`, the resource an ore is refined into, so that a recipe's material joins to the ore it is mined as. A name of the game's markup alone has none.
- **`blueprint_pools`** holds each pool's entries without their weights, since how a blueprint is drawn from a pool is not stated (`docs/game-data.md` "Who Gives a Blueprint").
- **A record it can't read**, a recipe with a cost of a struct it doesn't know among them, is left out whole, so that no recipe is written short. The references to no record such a record held are not counted beside it.

### Contracts, Factions and Standings

`factions`, `ladders`, `standings`, `contracts`, `areas`, `contract_areas` and `contract_pools`, by `ContractsExtraction` (#481, the legacy contracts #535).

- **Which contracts**: those of a `ContractGenerator`'s handlers in the fields that hold a `Contract` or a `CareerContract`, where neither the contract nor its handler is `notForRelease`. The handler's flag is kept since none of the contract definitions in the developer's logs named a contract only such a handler holds. Introductory contracts are kept.
- **A faction's `description`** is the text beside its name's key (`docs/game-data.md` "A Faction's Lore"), kept by "The Rules for Every Table", and only for the first faction of its name, so that a join by the name gives one row: on LIVE 4.10, 34 of the 39 factions have one, and 20 of the 21 that give a released contract. `contracts_now` gives it with each contract held, as `faction_description`, for a query (`docs/crew-member-query.md` "The Views"); the briefing doesn't send it while it leaves out the contracts held (#712).
- **The ladders**: each standing scope, without those whose every standing is named only by a placeholder (`<= PLACEHOLDER =>`), and its standings in the ladder's order with the reputation each needs. A contract on a placeholder's ladder has no ladder.
- **A contract's faction and ladder** are its handler's, null for a handler that names none, as a list's doesn't, or one the database lacks. Its range of standings is a career contract's.
- **`gives_reputation`** is the fixed amount of its `ContractResult_LegacyReputation` for its own faction and ladder, else for its faction, else, where its handler names no faction, of its first, as its size, never below 0, so that no sign reaches the LLM (`docs/crew-member-query.md` "The Views"); `reputation_outcome` says which way it goes. 0 where it gives none, and null where a calculated reputation stands for it, or the amount's record or the faction's is missing, so that another faction's amount is never taken for its own and "none" and "not known" are said apart.
- **The legacy contracts**: a `ContractGeneratorHandler_Legacy`'s `ContractLegacy` records hold little of their own, so each is read through the `MissionBrokerEntry` it names, and kept where the handler, the record and the entry are each released. Each is a row of `contracts` and its areas, as a contract's are, so that the ledger's join by ID (`docs/ledger-runs.md` "A Contract's Faction"), the views and the allow-list need no change:
  - its faction, ladder and standing from the entry's one reputation requirement; "at least" a standing as that standing through the last of its ladder, since the views read a contract as offered from its `min_standing` through its `max_standing`, where a null would read as no range; "equal to" as both; any other comparison, or more or fewer than one requirement, as no standings, counted
  - its reputation from the first of the entry's reward lists that holds one, by a contract's rule
  - its area from the entry's locality or place, never its handler's default
  - no pool, and not its aUEC, so that `contracts` keeps no column only the legacy contracts fill (`docs/game-data.md` "Contracts, Factions and Reputation").
- **Areas apart from contracts**: a locality holds a body with its moons and stations, which a row for each contract and place would repeat tens of thousands of times. An area's key is the record's full name, `MissionLocality.Nyx` and `StarMapObject.Levski`, so that a locality and a place of the same name stay two areas; a place a contract names alone is an area of itself. A place the places' table lacks is left out of its area and counted, and an area of such a place alone with it.
- **`contract_pools`' `pool_chance_share`** is the chance the pool is given, not that a blueprint of it is, which is not stated.
- **Left out**: the crime stat and the other prerequisites, the difficulty, the time to complete, a calculated reward, which the game's servers work out, and the givers, whose places are text (`docs/game-data.md` "Contracts, Factions and Reputation"). The ledger names a contract run's faction from `contracts` and `factions`, reading the files itself (`UniverseFile.ReadContracts`, `docs/ledger-runs.md` "A Contract's Faction").

### Mining and Refining

`provider_places`, `provider_rocks`, `rocks`, `rock_parts` and `refining_methods`, by `MiningExtraction` (#482).

- **A provider's place**: the places' walk reads, in each external container it opens from a `Child` that carries a `starMapRecord`, the body's `<body>/pivot.entxml`, and ties each `HarvestableProviderComponent`'s `preset` to that record (`ObjectContainers.Providers`). A `pivot.entxml` it can't read ties none, so that the places never fail for the mining's sake. A provider tied to no place the places' table holds is counted: the belts, the Lagrange fields, the clusters, the events and derelicts (#489, `docs/game-data.md` "Where a Resource Is Found"). Their rocks are in `provider_rocks` all the same.
- **`provider_rocks`**: `mined_by` is `ship`, `vehicle` or `on foot`, from the group's name, and `rock_share` a rock's `relativeProbability` over the sum of its group's, a harvestable that is no rock counted in the sum. Salvage, plants and a group of another name are left out. A rock two harvestables of a group spawn is one row, their weights added, and two groups of one name are one group.
- **A share is within one group at one place**, never across groups or places, since the groups' probabilities are on different scales (#378). So no table holds a figure that compares two places.
- **`rock_parts`**: an ore's least and greatest share of a rock as fractions. An ore of two parts, as Quantanium's rock holds, is one row from the least of its least shares to the greatest of its greatest, since the key is the rock and the ore.
- **`refining_methods`**: each method's name and the game's words for its speed and yield; not `quality`, which is a figure's ending.
- **Left out**: decay (#378), a part's probability and the mining figures, which no scenario asks for, and a refining method's yield, time and cost, which the archive lacks.

### What Is Not Known

Each is said as not known, in `query`'s description (#485, #495): heat and a quantum drive's fuel use (#376); decay and where a resource is best found across places (#378); prices and which shop sells an item (UEX's, `docs/security/cloud-services.md` "The Price Download"); what a port takes (GAME-18, `docs/game-data.md` "What Is Not There"); a calculated reward and what the board offers now; how a blueprint no released contract gives is got, unless it is a default one; and a refining method's figures.
