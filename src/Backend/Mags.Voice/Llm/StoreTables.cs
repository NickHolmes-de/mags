namespace Mags.Voice.Llm;

/// <summary>
/// The store's tables the app fills (docs/crew-member-store.md "The Tables"): <c>history</c> from the
/// ledger's derived model, <c>now</c> from what the game shows now, and the game's own data in <c>universe</c>, each column with
/// its kind (docs/crew-member-query.md "The Views"), so that a value read through a view is cleaned and rounded by the table's column. Every name,
/// word and date is written here by its adapter, a stop's name chosen through the store of places, so that a view works
/// out only figures. The views over them, the allow-list for queries, are <see cref="QueryViews"/>.
/// </summary>
public static class StoreTables
{
    public const string History = "history";
    public const string Now = "now";
    public const string Universe = "universe";

    /// <summary>The words of a yes-or-no column.</summary>
    public const string Yes = "yes";
    public const string No = "no";

    /// <summary><c>trip_fuel</c>'s <c>enough</c> where only a leg like the one that used the most would run the tank dry.</summary>
    public const string Tight = "tight";

    /// <summary><c>commands</c>' <c>bindings</c> when worked out from the player's own, read while the game runs.</summary>
    public const string PlayerBindings = "player";

    /// <summary><c>commands</c>' <c>bindings</c> when worked out from the game's defaults, while it does not run.</summary>
    public const string DefaultBindings = "default";

    private static readonly StoreColumn Name = new(StoreKind.Name);
    private static readonly StoreColumn Description = new(StoreKind.Description);
    private static readonly StoreColumn Word = new(StoreKind.Word);
    private static readonly StoreColumn Date = new(StoreKind.Date);
    private static readonly StoreColumn Key = new(StoreKind.Key);
    private static readonly StoreColumn Aeuc = new(StoreKind.Figure, StoreUnit.Aeuc);
    private static readonly StoreColumn Hours = new(StoreKind.Figure, StoreUnit.Hours);
    private static readonly StoreColumn Share = new(StoreKind.Figure, StoreUnit.Share);
    private static readonly StoreColumn Count = new(StoreKind.Figure, StoreUnit.Count);
    private static readonly StoreColumn Degrees = new(StoreKind.Figure, StoreUnit.Degrees);
    private static readonly StoreColumn DegreesWhole = new(StoreKind.Figure, StoreUnit.DegreesWhole);
    private static readonly StoreColumn BeatsPerMinute = new(StoreKind.Figure, StoreUnit.BeatsPerMinute);
    private static readonly StoreColumn Scu = new(StoreKind.Figure, StoreUnit.Scu);
    private static readonly StoreColumn Points = new(StoreKind.Figure, StoreUnit.Points);
    private static readonly StoreColumn KilometresPerSecond = new(StoreKind.Figure, StoreUnit.KilometresPerSecond);
    private static readonly StoreColumn Seconds = new(StoreKind.Figure, StoreUnit.Seconds);
    private static readonly StoreColumn Minutes = new(StoreKind.Figure, StoreUnit.Minutes);

    // A position's coordinate: a real number no view reads, so never rounded for a result.
    private static readonly StoreColumn Metres = new(StoreKind.Figure);

    private static StoreTable Table(string schema, string name, params (string Name, StoreColumn Kind)[] columns) =>
        new(schema, name, [.. columns.Select(c => new StoreTableColumn(c.Name, c.Kind))]);

    /// <summary>Each session: its local date and month, its hours in the universe, how it ended and the game's version.</summary>
    public static StoreTable Sessions { get; } = Table(History, "sessions",
        ("number", Key), ("day", Date), ("month", Date), ("hours", Hours), ("ended", Word), ("version", Word));

    /// <summary>
    /// Each closed run: its activity, ship, faction, the day and stop of its last earning, and its figures, its rate the
    /// ledger's own, none for a run of less than <c>LedgerMeasures.LeastWork</c>'s work, and the ships the player destroyed
    /// during its work.
    /// </summary>
    public static StoreTable Runs { get; } = Table(History, "runs",
        ("number", Key), ("session", Key), ("activity", Word), ("ship", Name), ("ship_class", Name), ("faction", Name), ("difficulty", Word),
        ("day", Date), ("month", Date), ("stop", Name), ("body", Name),
        ("earnings", Aeuc), ("costs", Aeuc), ("running_costs", Aeuc), ("profit", Aeuc), ("hours", Hours), ("rate", Aeuc), ("kills", Count), ("outcome", Word));

    /// <summary>Each open run: costs and no earning yet, in no figure, and its age in whole days when the table was written.</summary>
    public static StoreTable OpenRuns { get; } = Table(History, "open_runs",
        ("number", Key), ("session", Key), ("activity", Word), ("faction", Name), ("difficulty", Word), ("started", Date), ("costs", Aeuc), ("age", Count));

    /// <summary>
    /// Each ship's month, as the ledger's earnings by ship and running costs give it: its closed runs, their profit, its
    /// running costs in all and outside runs, the profit after the costs outside runs, and its hours flown.
    /// </summary>
    public static StoreTable ShipMonths { get; } = Table(History, "ship_months",
        ("ship", Name), ("month", Date), ("runs", Count), ("profit", Aeuc), ("running_costs", Aeuc), ("outside_runs", Aeuc),
        ("profit_after", Aeuc), ("flown", Hours), ("outcome", Word), ("outcome_after", Word));

    /// <summary>
    /// Each route one way, by ship, as the fuel report gives it: its legs with a hydrogen figure, the legs spoiled, and the
    /// median and quartiles of a leg's hydrogen, none under four legs.
    /// </summary>
    public static StoreTable Routes { get; } = Table(History, "routes",
        ("ship", Name), ("from_stop", Name), ("to_stop", Name), ("legs", Count), ("spoiled", Count),
        ("usual", Share), ("low", Share), ("high", Share));

    /// <summary>What the figures leave out, one row: the open runs and their costs, what is kept apart, and the entries waiting for a label.</summary>
    public static StoreTable Books { get; } = Table(History, "books",
        ("open_runs", Count), ("open_costs", Aeuc), ("apart_spent", Aeuc), ("apart_income", Aeuc), ("unlabelled", Count));

    /// <summary>Each entry, a change of the balance, with its place: in a run, a running cost, kept apart, unplaced or unwatched.</summary>
    public static StoreTable Entries { get; } = Table(History, "entries",
        ("number", Key), ("run", Key), ("open_run", Key), ("day", Date), ("month", Date), ("amount", Aeuc),
        ("place", Word), ("activity", Word), ("part", Word), ("cost_kind", Word), ("ship", Name), ("ship_class", Name));

    /// <summary>Each leg, by its departure: its ship, its stops and their bodies, its fuel used, and what spoiled it.</summary>
    public static StoreTable Legs { get; } = Table(History, "legs",
        ("number", Key), ("ship", Name), ("ship_class", Name), ("from_stop", Name), ("from_body", Name),
        ("to_stop", Name), ("to_body", Name), ("day", Date), ("month", Date), ("hydrogen", Share), ("quantum", Share),
        ("spoiled", Word), ("version", Word));

    /// <summary>Each stop's arrival, a visit: the arrival of each leg that has one.</summary>
    public static StoreTable Stops { get; } = Table(History, "stops",
        ("number", Key), ("leg", Key), ("stop", Name), ("body", Name), ("ship", Name), ("ship_class", Name),
        ("day", Date), ("month", Date));

    /// <summary>Each running cost: its ship, the stop it was paid at, its kind and amount, and whether it counts against a run.</summary>
    public static StoreTable RunningCosts { get; } = Table(History, "running_costs",
        ("number", Key), ("ship", Name), ("ship_class", Name), ("stop", Name), ("body", Name), ("kind", Word),
        ("amount", Aeuc), ("day", Date), ("month", Date), ("against_run", Word));

    /// <summary>
    /// Each purchase: its day and month, the stop and body at its time, the shop's name, the item's class as the game
    /// writes it, how many, and its price, null where no balance change confirmed it.
    /// </summary>
    public static StoreTable Purchases { get; } = Table(History, "purchases",
        ("number", Key), ("day", Date), ("month", Date), ("stop", Name), ("body", Name), ("shop", Name), ("item_class", Name),
        ("quantity", Count), ("price", Aeuc));

    /// <summary>
    /// Each ship lost: its day and month, the stop and body at its time, the ship, the reason as a fixed word, the closed
    /// run at work then, the claim's fee, the contracts failed with it and what they would usually have paid, the cost
    /// and whether every part of it is known.
    /// </summary>
    public static StoreTable Losses { get; } = Table(History, "losses",
        ("number", Key), ("day", Date), ("month", Date), ("stop", Name), ("body", Name), ("ship", Name), ("ship_class", Name),
        ("reason", Word), ("run", Key), ("claim", Aeuc), ("failed", Count), ("usual_lost", Aeuc), ("cost", Aeuc), ("complete", Word));

    /// <summary>
    /// What the game shows now, one row while it is known: where the player is, the ship, whether as its pilot, its fuels
    /// as shares, the quantum target, whether it has landed, the jurisdiction last entered, and whether the charts may be
    /// out of date, the store of places being from another build than the game's. Never the vitals (DATA-23).
    /// </summary>
    public static StoreTable State { get; } = Table(Now, "state",
        ("place", Name), ("body", Name), ("system", Name), ("ship", Name), ("ship_class", Name), ("pilot", Word),
        ("hydrogen", Share), ("quantum", Share), ("target", Name), ("landed", Word), ("jurisdiction", Name), ("charts_dated", Word));

    /// <summary>
    /// The fuel for the trip from where the player is to the quantum target: one row for each fuel with a leg of that route
    /// in this ship, with the ship, the stop it is at, the target and the fuel, the legs, the usual and the most a leg used
    /// (the usual from three legs, each never below 0), what is in the tank, whether the fuel is enough (<c>yes</c>,
    /// <c>tight</c> or <c>no</c>), and after each what would be left or, where the tank would run dry, what it would be
    /// short by, so that no figure is below 0 (docs/voice-llm-readings.md "A Reading Whose Sign Matters"). A figure with
    /// no reading or too few legs is null, and under three legs the reason says so. With no fuel's leg, one row with no
    /// fuel and no figure, whose reason says why.
    /// </summary>
    public static StoreTable TripFuel { get; } = Table(Now, "trip_fuel",
        ("ship", Name), ("from_stop", Name), ("to_stop", Name), ("fuel", Word), ("reason", Word), ("enough", Word),
        ("legs", Count), ("usual", Share), ("most", Share), ("in_tank", Share), ("left_after_usual", Share), ("left_after_most", Share),
        ("short_after_usual", Share), ("short_after_most", Share));

    /// <summary>
    /// The player's character now, one row while the stream shows it, none without: each vital as the game-state layer holds
    /// it, unrounded, with its band (<see cref="StatusBands"/>, worked out from the unrounded reading; <c>unknown</c> with no
    /// value, null while the band's threshold is not set), whether the air is breathable, the outside temperature and the
    /// crime stat; and from <c>Game.log</c>'s moments held in memory, the minutes since the crime stat last rose in this
    /// session, and the last wound's word (<c>bleeding</c> or <c>downed</c>) since the player last spawned with the minutes
    /// since it, each null with none. The vitals and the wound are health data and leave only through the view of this
    /// table (DATA-23).
    /// </summary>
    public static StoreTable Player { get; } = Table(Now, "player",
        ("health", Share), ("health_band", Word), ("oxygen", Share), ("oxygen_band", Word), ("food", Share), ("food_band", Word),
        ("drink", Share), ("drink_band", Word), ("body_temperature", Degrees), ("body_temperature_band", Word),
        ("heart_rate", BeatsPerMinute), ("heart_rate_band", Word), ("breathable", Word), ("outside_temperature", DegreesWhole), ("crime_stat", Count),
        ("crime_stat_raised_minutes", Minutes), ("wound", Word), ("wound_minutes", Minutes));

    /// <summary>
    /// The ship the player sits in, one row while the stream shows it and a ship is seated, none else: its states as their
    /// words (<c>unknown</c> where not known), its fuels, decoys, noise, hull and shields as the layer holds them with the
    /// bands, how long the hydrogen lasts at this burn (or the fixed reason it can't be said), and how many lights are lit,
    /// null with <c>unknown</c> as the band when a light's state is not known.
    /// </summary>
    public static StoreTable Ship { get; } = Table(Now, "ship",
        ("ship", Name), ("power", Word), ("shield_power", Word), ("gear", Word), ("vtol", Word), ("landed", Word),
        ("hydrogen", Share), ("quantum", Share), ("hydrogen_lasts", Word), ("decoys", Count), ("noise", Count),
        ("hull", Share), ("hull_band", Word), ("shields", Share), ("shields_band", Word), ("warning_count", Count), ("warning_band", Word));

    /// <summary>Each warning light lit, its system's word and its level.</summary>
    public static StoreTable Warnings { get; } = Table(Now, "warnings", ("light", Word), ("level", Word));

    /// <summary>
    /// Each contract the player is on in this run of the game (docs/crew-member-store.md "The Tables"): its faction, by
    /// the order of docs/ledger-runs.md "A Contract's Faction", its difficulty as a fixed word, null for none, and the minutes since it was taken. Never its ID
    /// or its definition.
    /// </summary>
    public static StoreTable ContractsHeld { get; } = Table(Now, "contracts", ("faction", Name), ("difficulty", Word), ("minutes_since_taken", Minutes));

    /// <summary>
    /// Each fixed phrase (docs/voice-commands.md "The First List"): the phrase, the category and name the game's
    /// key-bindings screen shows its action under, cleaned (GAME-13), null for an action not in the bindings table,
    /// whether the action has a keyboard binding, and which bindings that was worked out from: <see cref="PlayerBindings"/>
    /// while the game runs, else <see cref="DefaultBindings"/>.
    /// </summary>
    public static StoreTable Commands { get; } = Table(Now, "commands",
        ("phrase", Word), ("category", Name), ("action", Name), ("bound", Word), ("bindings", Word));

    /// <summary>
    /// The places of the store of places: each with its record's name (the game's key), its kind, the place it is on,
    /// its body and system, whether the starmap shows it, and its own description, without any sentence holding a digit,
    /// null when nothing is left of it (docs/universe-store.md "The Places in It").
    /// </summary>
    public static StoreTable Places { get; } = Table(Universe, "places",
        ("number", Key), ("record", Word), ("name", Name), ("kind", Word), ("on_place", Key), ("body", Name), ("system", Name),
        ("shown", Word), ("description", Description));

    /// <summary>Each place's services, by the store's keys.</summary>
    public static StoreTable PlaceServices { get; } = Table(Universe, "place_services",
        ("place", Key), ("service", Word));

    /// <summary>
    /// Each place's position in metres within its system, by its number, for the places that have one. No view reads it
    /// (docs/crew-member-query.md "The Views"): only <c>distance_km</c> does, so that a query gives a distance the code
    /// works out and never a position.
    /// </summary>
    public static StoreTable PlacePositions { get; } = Table(Universe, "place_positions",
        ("place", Key), ("x", Metres), ("y", Metres), ("z", Metres));

    /// <summary>
    /// Each entity name that stands for a place in the game's logs, such as <c>OOC_Stanton_1b_Aberdeen</c>, by the place's
    /// number. No view reads it: the stops' names are mapped through the store of places (docs/locations.md "Stops Named
    /// by the Store").
    /// </summary>
    public static StoreTable PlaceEntities { get; } = Table(Universe, "place_entities",
        ("place", Key), ("entity_name", Word));

    /// <summary>
    /// Each ship record a player may own (docs/universe-store.md "Ships"): its class (the game's key), the class as the
    /// ledger speaks it, its display name, whether it is the record its name stands for, its kind, maker, career and role,
    /// its crew, and its cargo, ore hold, tanks, shields, power and cooling, each summed over its stock loadout, and its
    /// quantum drive's speed, each null where it has none; and the game's text about it, without any sentence holding a
    /// digit.
    /// </summary>
    public static StoreTable Ships { get; } = Table(Universe, "ships",
        ("class", Word), ("ship", Name), ("name", Name), ("stock", Word), ("kind", Word), ("manufacturer", Name),
        ("career", Name), ("role", Name), ("crew_count", Count), ("cargo_scu", Scu), ("ore_scu", Scu),
        ("hydrogen_scu", Scu), ("quantum_fuel_scu", Scu), ("shield_points", Points), ("shield_regen_points_per_second", Points),
        ("power_segments", Count), ("coolant_units", Points), ("quantum_speed_km_per_second", KilometresPerSecond),
        ("description", Description));

    /// <summary>Each component, ship's gun and missile of a ship's flattened stock loadout, by the ship's class and the item's record.</summary>
    public static StoreTable ShipLoadouts { get; } = Table(Universe, "ship_loadouts",
        ("ship", Word), ("item", Word));

    /// <summary>
    /// Each item a player can hold (docs/universe-store.md "Items and Components"): its record (the game's key), its name,
    /// its type as the game has it, its size, its grade from A to D, its class and its maker.
    /// </summary>
    public static StoreTable Items { get; } = Table(Universe, "items",
        ("item", Word), ("name", Name), ("type", Word), ("size", Count), ("grade", Word), ("class", Word), ("manufacturer", Name));

    /// <summary>Each ship component of the core types among the items, with its stats, each null where it doesn't apply.</summary>
    public static StoreTable Components { get; } = Table(Universe, "components",
        ("item", Word), ("power_segments", Count), ("power_draw_segments", Count), ("shield_points", Points),
        ("shield_regen_points_per_second", Points), ("shield_downed_delay_seconds", Seconds), ("shield_damaged_delay_seconds", Seconds),
        ("coolant_units", Points), ("quantum_speed_km_per_second", KilometresPerSecond), ("spool_seconds", Seconds),
        ("cooldown_seconds", Seconds), ("capacity_scu", Scu));

    /// <summary>
    /// Each blueprint that names the item it makes (docs/universe-store.md "Blueprints"): its record, the item, its first
    /// tier's time, and whether every player has it.
    /// </summary>
    public static StoreTable Blueprints { get; } = Table(Universe, "blueprints",
        ("blueprint", Word), ("item", Word), ("craft_minutes", Minutes), ("default_blueprint", Word));

    /// <summary>
    /// Each material of a blueprint's first tier: its slot, the resource or the item, its amount or count, the least
    /// quality it takes, and, where the recipe lets the player choose, how many of the choice are taken.
    /// </summary>
    public static StoreTable RecipeParts { get; } = Table(Universe, "recipe_parts",
        ("blueprint", Word), ("slot", Name), ("resource", Word), ("item", Word), ("amount_scu", Scu), ("item_count", Count),
        ("least_quality", Count), ("pick_count", Count));

    /// <summary>Each resource of the game, its name, and the resource it is refined into.</summary>
    public static StoreTable Resources { get; } = Table(Universe, "resources",
        ("resource", Word), ("name", Name), ("refined", Word));

    /// <summary>Each blueprint each blueprint pool holds, without its weight.</summary>
    public static StoreTable BlueprintPools { get; } = Table(Universe, "blueprint_pools",
        ("pool", Word), ("blueprint", Word));

    /// <summary>
    /// Each faction (docs/universe-store.md "Contracts, Factions and Standings"), its name, and the game's text about it,
    /// without any sentence holding a digit.
    /// </summary>
    public static StoreTable Factions { get; } = Table(Universe, "factions",
        ("faction", Word), ("name", Name), ("description", Description));

    /// <summary>Each standing scope that is no placeholder: a ladder, as a player says it, and its name.</summary>
    public static StoreTable Ladders { get; } = Table(Universe, "ladders",
        ("ladder", Word), ("name", Name));

    /// <summary>Each standing of a ladder, its name, and the reputation it needs.</summary>
    public static StoreTable Standings { get; } = Table(Universe, "standings",
        ("ladder", Word), ("standing", Word), ("name", Name), ("min_reputation", Count));

    /// <summary>
    /// Each released contract: its ID, its definition, its title, its template, its handler's faction and ladder, the
    /// standings it is offered at, and the fixed reputation it gives, null where that is calculated.
    /// </summary>
    public static StoreTable Contracts { get; } = Table(Universe, "contracts",
        ("id", Word), ("name", Word), ("title", Name), ("kind", Name), ("faction", Word), ("ladder", Word),
        ("min_standing", Word), ("max_standing", Word), ("gives_reputation", Count), ("reputation_outcome", Word));

    /// <summary>Each place of each area a contract is offered in: a locality's places, and a place a contract names alone, as itself.</summary>
    public static StoreTable Areas { get; } = Table(Universe, "areas",
        ("area", Word), ("place", Word));

    /// <summary>Each area a contract is offered in.</summary>
    public static StoreTable ContractAreas { get; } = Table(Universe, "contract_areas",
        ("contract", Word), ("area", Word));

    /// <summary>Each blueprint pool a contract gives, and the chance the pool is given: not that a blueprint of it is.</summary>
    public static StoreTable ContractPools { get; } = Table(Universe, "contract_pools",
        ("contract", Word), ("pool", Word), ("pool_chance_share", Share));

    /// <summary>Each mining provider tied to its place (docs/universe-store.md "Mining and Refining").</summary>
    public static StoreTable ProviderPlaces { get; } = Table(Universe, "provider_places",
        ("provider", Word), ("place", Word));

    /// <summary>Each rock a provider's ship, vehicle or on-foot group may hold, and its share within the group.</summary>
    public static StoreTable ProviderRocks { get; } = Table(Universe, "provider_rocks",
        ("provider", Word), ("mined_by", Word), ("rock", Word), ("rock_share", Share));

    /// <summary>Each rock, and its name.</summary>
    public static StoreTable Rocks { get; } = Table(Universe, "rocks",
        ("rock", Word), ("name", Name));

    /// <summary>Each ore of a rock, and its least and greatest share of it.</summary>
    public static StoreTable RockParts { get; } = Table(Universe, "rock_parts",
        ("rock", Word), ("ore", Word), ("least_share", Share), ("most_share", Share));

    /// <summary>Each refining method, its name, and its speed and yield as the game's words.</summary>
    public static StoreTable RefiningMethods { get; } = Table(Universe, "refining_methods",
        ("method", Word), ("name", Name), ("speed", Word), ("yield", Word));

    /// <summary>The schemas the app fills, each one database.</summary>
    public static IReadOnlyList<string> Schemas { get; } = [History, Now, Universe];

    /// <summary>Every table, by schema.</summary>
    public static IReadOnlyList<StoreTable> All { get; } =
        [Sessions, Runs, OpenRuns, ShipMonths, Routes, Books, Entries, Legs, Stops, RunningCosts, Purchases, Losses, State, TripFuel, Player, Ship, Warnings, ContractsHeld, Commands, Places, PlaceServices, PlacePositions, PlaceEntities, Ships, ShipLoadouts, Items, Components, Blueprints, RecipeParts, Resources, BlueprintPools, Factions, Ladders, Standings, Contracts, Areas, ContractAreas, ContractPools, ProviderPlaces, ProviderRocks, Rocks, RockParts, RefiningMethods];

    /// <summary>The kind of every table's column, by <c>schema.table.column</c>, as SQLite's column metadata names it.</summary>
    public static IReadOnlyDictionary<string, StoreColumn> Kinds { get; } = All
        .SelectMany(t => t.Columns.Select(c => (Key: $"{t.Schema}.{t.Name}.{c.Name}", c.Kind)))
        .ToDictionary(c => c.Key, c => c.Kind, StringComparer.Ordinal);
}
