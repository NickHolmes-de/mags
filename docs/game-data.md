# The Game's Data

What the game's archive, `Data.p4k`, holds about ships, items, blueprints, contracts, factions, mining and refining that the extraction does not read yet, how the game's names join, and what the archive does not hold, so that a task that extends the store starts from what is known, and a community service is asked only for what the archive lacks (`docs/security/cloud-services.md` "The Price Download"). What the extraction reads, and the rules it reads it by, is `docs/universe-store.md` "The Tables" and the extraction's code (`Mags.GameData`'s `Extraction/`); the places are `docs/locations.md`.

The facts are from #372's, #373's, #534's and #671's probes of LIVE 4.10 (`sc-alpha-4.10.0`, build 13220821), read on the PC with the repo's own readers from throwaway code that is not committed. Where the developer's logs were checked against the archive, the probes only counted the lines and read out none. A probe of a later build may find them moved.

## Ships

Ships and items are one kind of record, `EntityClassDefinition` in the DataForge database (`docs/locations.md` "The DataForge Database"): an item holds `SAttachableComponentParams`, and a ship or vehicle `VehicleComponentParams` as well. What a record is depends on which parameter structs its `Components` holds. The store's ships, their sums, their stock loadouts and their text are `docs/universe-store.md` "Ships".

- **A ship's text** is `VehicleComponentParams.vehicleDescription`, a `global.ini` key (`@vehicle_DescANVL_Asgard`) whose text opens with a `Manufacturer:` and a `Focus:` line, then the maker's prose, its lines separated by `\n` as two characters. On LIVE 4.10 the prose runs to about 360 characters, 730 at most. Copies of a ship (AI crews, editions) mostly share their ship's key; wrecks name `@procedural_text_null`, which has no text.

### The Claim

- **Per ship**, `StaticEntityClassData`'s `SEntityInsuranceProperties.shipInsuranceParams` holds `baseWaitTimeMinutes` (a `single`), `mandatoryWaitTimeMinutes` (a `single`) and `baseExpeditingFee` (a `uint32`, in aUEC): the Asgard's are 17, 4.25 and 9,430.
- **For every claim**, `ItemRecoveryConfigurationParams.GlobalItemRecovery`'s `economyParams` holds `claimCostMultiplier` 0.003 and `maxExpeditedClaimCostMultiplier` 0.0003, among others. They multiply a value the record doesn't name, most likely the ship's price, which the archive doesn't hold. So the claim's price is not given ("What Is Not There").

## Items and Components

The store's items and components are `docs/universe-store.md` "Items and Components". What it reads them by:

- **The grade is the field**, `AttachDef.Grade` 1 to 4, never the description's "Grade: C": a few grade-1 components say "Bespoke", and 2 coolers' text disagrees with their field.
- **The class is only text**: no field holds it, only the description's `Class: Military` line, on the components that have one. Weapons and missiles have none.
- **A shop's flag says little**: `SCItemPurchasableParams` says only that an item can be shown in a shop, not that one sells it ("What Is Not There").

### A Component's Stats

The stats the store keeps are read from each item's own `Components`, at the default quality (`CraftingGlobalParams.defaultCompositionQuality`, 500; "A Recipe"). These are there and not extracted:

| Stat | Where | Unit | Example |
|---|---|---|---|
| A shield's resistance and absorption | `ShieldResistance`, `ShieldAbsorption`: six `Min` and `Max` pairs, one per damage type | ratios | |
| A quantum drive's fuel use | `SCItemQuantumDriveParams.quantumFuelRequirement`, and the `Travelling` state's consumption of `QuantumFuel` (an `SMicroResourceUnit`, with an `ItemResourceDynamicAmountQuantumTravelFuel` override that has no fields) | the requirement's not stated; the consumption in micro-units a second | Odyssey: 0.0109; 22 |
| Heat | `SEntityPhysicsControllerParams.temperature`: the overheat, warning and recovery temperatures, and each state's `baselineTemperatureChange`; each state's EM and IR `nominalSignature` | kelvin; signature | Maelstrom: overheat at 423 K, EM 9,900 |

A radar's figures were not probed.

## Blueprints

The store's blueprints, recipes, resources and pools are `docs/universe-store.md` "Blueprints".

### A Recipe

- **What a slot's quality does**: each slot's `context` names the stat its material's quality changes (`CraftingGameplayPropertyDef`, such as `GPP_ItemResource_PowerGeneration`) and how, over quality from 0 to 1,000. The Jennet's stator cores give a segment of power less below 400 and one more from 900. So a component's stats in the store are its stats at the default quality, 500.
- **Its category**: the blueprint's `category`, a `BlueprintCategoryRecord` (`VehicleComponentS0`). 937, the armour's, also point to an empty `CraftingResearch`.

### Who Gives a Blueprint

- **A contract gives a pool**: a `BlueprintRewards` among its results names the pool, a `chance` and `missionResults`, the outcomes it is given on. Most likely one blueprint is drawn from the pool by each entry's `weight`. The archive doesn't say, so the store keeps no weight.
- **Others give pools too**: `ScenarioProgress.RoX_ScenarioProgress` (an event's reward tiers, 25 pools) and `MissionModifier_TemporaryBlueprint` (2). Neither is extracted.
- **Who offers a blueprint is given for 694 of the 1,635**, through the pools released contracts give. Besides the 9 default blueprints, the other 932 are in a pool no released contract gives (60) or in no pool at all (872) ("What Is Not There").

## Contracts, Factions and Reputation

The store's contracts, legacy contracts included, their areas and pools, the factions, the ladders and their standings are `docs/universe-store.md` "Contracts, Factions and Standings". These are there and not extracted:

- **A faction's other lore**: `global.ini` holds, beside a faction's `_RepUI_Name` and `_RepUI_Description` ("A Faction's Lore"), its `_RepUI_Headquarters` ("Mars, Sol System"), `_Focus`, `_Founded` and `_Leadership`: lore rather than where the faction offers work.
- **A ladder's map**: `standingMap`'s `reputationCeiling` and `initialReputation`, and each standing's drift (`driftReputation` over `driftTimeHours`) and `gated`, whose meaning is not stated.
- **A contract's other prerequisites**: a crime stat's range, a reputation range or its exclusion, contracts completed before (by tag), and a location's property.
- **Its difficulty and time**: `contractResults.difficulty` (four ratings, such as `Hard_PvE_or_Easy_PvP_action_5`) and `timeToComplete`, a `single` whose unit is not stated. A legacy contract's `missionDifficulty` is 2 or 3 instead.
- **A legacy contract's aUEC**: its broker entry's `missionReward.reward`, an `int32` in `UEC`, a fixed amount on all of them, which no other contract has. Which of its five reward lists is which outcome is not stated; only the first holds an amount.
- **The other broker entries**: the `MissionBrokerEntry` records no released `ContractLegacy` names are an older form of mission, with their own givers, rewards and localities, not traced further.
- **When a contract is shared**, nothing found says whether the others gain its reputation. Only a reputation prerequisite has `includePrerequisiteWhenSharing`.

### A Faction's Lore

- **No field of the record names it**: `FactionReputation` holds `displayName` and no description; its `reputationContextPropertiesUI` names only how its standings are sorted and shown.
- **The key beside its name's**: a `displayName` of `@<prefix>_RepUI_Name` or `@<prefix>_RepUI_DisplayName` has its text at `@<prefix>_RepUI_Description` (`@Crusader_RepUI_Name`, `@Crusader_RepUI_Description`), so the extraction joins them by the key (`ContractsExtraction.DescriptionKey`). On LIVE 4.10 that gives 35 of the 39 factions a text, and 34 keep one: every sentence of Unified Distribution Management's holds a digit (`docs/universe-store.md` "The Rules for Every Table").
- **The four it misses**: two whose name is a placeholder (`Iasi`, the Interstellar Cartography Centre), Wildstar Racing (`@RacingRep_Guild_DisplayName`, with no description key) and Recco Battaglia (`@mg_battaglia_contractor`), whose text is at `@ReccoBattaglia_RepUI_Description`, which nothing in the record joins to it. Battaglia gives 25 released contracts; every other faction that gives one has its text.
- **More texts than factions**: `global.ini` holds descriptions for groups with no `FactionReputation` record, such as Crusader Security's and the Nine Tails'. They join to nothing, and are not read.

### Where a Contract Is Offered

- **By area, not by a person**: the store's areas are the localities and places a contract's prerequisites name, the store of places' own keys.
- **A person who gives contracts**: 23 `MissionGiver` records name a giver's entity, its faction and a `headquarters`. The in-person givers' places are text only: `@ReccoBattaglia_RepUI_Location` is "Levski, Delamar, Nyx". The organisations' are lore or a placeholder. A legacy contract's giver (`missionGiverRecord`) has no faction field.

## Mining

The store's providers' places, their rocks, the rocks' parts and the refining methods are `docs/universe-store.md` "Mining and Refining".

### Where a Resource Is Found

- **The chain**: a `HarvestableProviderPreset` holds `harvestableGroups`, each with a `groupProbability` and its harvestables' `relativeProbability`; a `HarvestablePreset` names the rock's `entityClass`; the rock's `MineableParams.composition`, a `MineableComposition`, holds its parts; each part's `MineableElement` names its ore and its mining figures (instability, resistance and its optimal window), and each part a probability and a quality scale, none of them extracted; the ore's `refinedVersion` names the resource recipes take. The rocks hold 26 ores, which refine into exactly the recipes' 26 materials, and 7 gems, which have none.
- **A belt's or a Lagrange field's provider** is named in its own container (`aaronhalo.socpak`, `childcloud_s1_l1_01.socpak`), only inside binary `.soc` entries, and the `Child` that names that container carries no `starMapRecord`. So those providers are tied to no place (#489). The other providers no container names are events, derelicts and generic clusters.
- **Across places**, the groups' probabilities are on different scales (6 on the planets, 0.3 in the Aaron Halo), so a rock's chance compares within a provider only, "the best spots" across places is not given, and what spawns is the game's servers' (#378).

### Decay in the Hold

Only raw Quantanium decays: its `ResourceType` has a `ResourceTypeVolatility` with `healthDecayPerSecond` 0.0675, and its cargo boxes an `SHealthComponentParams.Health` of 1,000. No unit says how these make a time (#378).

## Refining

- **Only names and words**: the 9 `RefiningProcess` records give a `refiningSpeed`, a `refiningQuality` and a `processName`, which the store keeps; the details key gives the game's own words, such as "High Yield // Low Cost // Slowest".
- **No figures**: no yield, time or cost for a method, an ore or a refinery is in the database. `CraftingProcess_Refining` and its `refinedOutput` are defined but have no instance. No other source is taken for them, so the crew member says it doesn't know (`docs/security/cloud-services.md` "The Price Download").

## How the Game's Names Join

- **`Game.log`'s purchase line** (`docs/game-log.md` "The Crew Member's Lines") names `itemClassGUID[…]`, which is the record's GUID, and `itemName[…]`, which is the record's name without `EntityClassDefinition.`, compared without case. In the developer's logs, every purchase line but one named a record both ways, the same record each time, ships among them.
- **`vehicle.state.class_name`** (`docs/telemetry-stream.md`) is the ship's class, the same form of name as the purchase line's ships. It was not checked against the stream, which only the ledger holds.
- **`Game.log`'s blueprint line** (`Received Blueprint: <item>`, `docs/game-log.md` "The Crew Member's Lines") names the item's display name. Matched to the items blueprints make, by the `global.ini` text of their name keys, 1,609 of the 1,620 names name one item; 11 name variants of one. In the developer's logs of this build, each of the 34 lines named one item, and so one blueprint.
- **`Game.log`'s contract marker** (`docs/game-log-travel.md` "Contracts") names `contract [<definition>]`, a contract's `debugName`; `contractDefinitionId[…]`, its `id`; and `generator name […]`, its `ContractGenerator` record's name. 13 of the 14 definitions seen named exactly one contract, its ID matched each time, and every generator name was a record's. 15 names stand for two contracts each, such as `Refueling_Decoy_Nyx`, and 7 contracts have none, so the ID is the exact key. A legacy contract is named the same way: its `ContractLegacy`'s `id` and `debugName`, 54 of them in the developer's logs; its broker entry's record name is the `debugName` too, but its GUID is not the `id`. Some definitions keep their name and change their ID between builds, so an ID from an older build's log may find nothing (#545).
- **A contract to its faction**: through its handler's `factionReputation`, not the definition's first part. The ledger takes it from there, by the definition's ID, with the first part as a fallback (`docs/ledger-runs.md` "A Contract's Faction").
- **A blueprint to a contract**: blueprint → the pools that hold it → the contracts whose results give those pools → each one's faction, standings and area.
- **A recipe to where its materials are mined**: a recipe names refined resources; an ore's `refinedVersion` names its refined resource; a `MineableElement` names its ore; and so on up to the provider and its place ("Where a Resource Is Found").
- **A contract's area to the places**: `MissionLocality` and `StarMapObject` records, the store of places' keys ("What Is Kept" in `docs/locations.md`).
- **A ship to its components**: the stock loadout's entries, by port. **A component to its stats**: its own record's `Components`. **A name to its text**: `global.ini`, as for the places.

## What Is Not There

The app reads only the archive's open entries, never decrypting one or holding a key to one (GAME-18): CIG chose to encrypt them, which says "not this", the open entries give every fact the scenarios need but a port's largest size, and the shop inventories would give no live prices. With no key in the code, neither the secret scan nor a reader of the repo has one to weigh. A patch that moves a needed fact into an encrypted entry takes it away; the probes of a new build find that. So a fact found only in an encrypted entry is among these.

Each stays "not given" or "partial" in `docs/crew-member-facts.md` "The Facts and Their Sources", or goes to another source:

- **Prices, and which shop sells an item**: set by the game's servers. `Data\Scripts\ShopInventories\` holds 120 files named for shops, Port Olisar's among them, which left the game years ago, and they are encrypted. They come from UEX (`docs/security/cloud-services.md` "The Price Download").
- **The claim's price**: only the multiplier is there ("The Claim"). The ledger may give it, as the debit after a claim, once `Game.log`'s claim line is read (#370).
- **A port's largest size**, and so what else fits: a port's size is known only through what fills it, the item's `AttachDef.Size`. Its own smallest and largest are in each ship's `Data\Scripts\Entities\Vehicles\Implementations\Xml\<ship>.xml`, which is encrypted, and the ship's `SItemPortContainerComponentParams` lists only its controllers' ports. A loadout in a file under `Data\Scripts\Loadouts` is encrypted too.
- **The quantum fuel a jump takes**: the drive's fields are there ("A Component's Stats"), but their units and how they turn into fuel over a distance are not stated. The fuel a leg takes stays the ledger's (`docs/ledger-measures.md` "The Fuel a Leg Usually Takes"), which has quantum fuel only from 5.0's stream (#376).
- **Heat as one figure**: the archive gives the temperatures and the rate of change per state, not a single "runs hotter" number. Which of them a comparison uses is #376.
- **Which record is the player's version of a ship**, when asked by name: no field marks the one a player owns, so the store picks one by a rule (`docs/universe-store.md` "Ships").
- **How 932 blueprints are got**: they are in no pool a released contract gives ("Who Gives a Blueprint"). Whether one drops as loot, comes from an event, or can't be got yet is not in the database.
- **A contract's aUEC reward**, when it is calculated: the game's servers work it out.
- **What the contract board offers now**: the archive says what may be offered, at which standings and where, not what is offered at a moment.
- **Where an in-person giver stands**: only as text ("Where a Contract Is Offered").
- **How long a resource lasts in the hold, and where it is most likely found across places** (#378).
- **A refining method's yield, time and cost**: only its name and a line of text ("Refining"). No source is taken for them (`docs/security/cloud-services.md` "The Price Download").
