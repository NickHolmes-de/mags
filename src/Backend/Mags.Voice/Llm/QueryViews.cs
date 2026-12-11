using Mags.Store.Queries;

namespace Mags.Voice.Llm;

/// <summary>
/// The allow-list for the LLM's queries (docs/crew-member-query.md "The Views", DATA-13, docs/voice-llm-allow-list.md "The Allow-List"): the views a
/// query may read, over the store's tables (<see cref="StoreTables"/>), and the tables' columns they read, so that no
/// query reaches a value the views don't hold. Each view is joined already where a question usually joins, works out
/// only figures, each named with its unit's ending, and takes every name, word and date from a table's column, written
/// by its adapter. A column is added to a view only with its row in docs/voice-llm-allow-list.md "The Allow-List".
/// </summary>
public static class QueryViews
{
    /// <summary>
    /// Each closed run, with its activity, ship, faction, the local date and stop where its work ended, and its figures:
    /// its rate the ledger's own, none for a run of less than a minute's work, so that a query and the report agree, and
    /// the ships the player destroyed during its work.
    /// </summary>
    public const string Runs =
        "CREATE TEMP VIEW runs AS SELECT number AS run, activity, ship, faction, difficulty, day, month, stop, body, " +
        "profit AS profit_auec, hours, running_costs AS running_costs_auec, rate AS rate_per_hour, outcome, kills AS kill_count " +
        "FROM history.runs";

    /// <summary>Each leg, by its departure: its ship, its two stops and their bodies, the fuel it used as shares, and what spoiled it.</summary>
    public const string Legs =
        "CREATE TEMP VIEW legs AS SELECT number AS leg, ship, from_stop, from_body, to_stop, to_body, day, month, " +
        "hydrogen AS hydrogen_share, quantum AS quantum_share, spoiled, version " +
        "FROM history.legs";

    /// <summary>Each arrival at a stop, a visit, with the leg it ended and the ship it was made in.</summary>
    public const string Stops =
        "CREATE TEMP VIEW stops AS SELECT leg, stop, body, ship, day, month " +
        "FROM history.stops";

    /// <summary>Each running cost: its ship, the stop it was paid at, its kind and amount, and whether it counts against a run.</summary>
    public const string RunningCosts =
        "CREATE TEMP VIEW running_costs AS SELECT ship, stop, body, kind, amount AS amount_auec, day, month, against_run " +
        "FROM history.running_costs";

    /// <summary>
    /// Each purchase: its day and month, the stop and body at its time, the shop, the item by its name in the universe's
    /// items where a store knows its class, the record's name the purchase line gives exactly, null where none does, and its class as the game writes it, how many, and its
    /// price, null where no balance change confirmed it, so that a price never comes from the client's own figure.
    /// </summary>
    public const string Purchases =
        "CREATE TEMP VIEW purchases AS SELECT p.day, p.month, p.stop, p.body, p.shop, i.name AS item, p.item_class, " +
        "p.quantity AS item_count, p.price AS price_auec " +
        "FROM history.purchases p LEFT JOIN universe.items i ON i.item = p.item_class";

    /// <summary>
    /// Each ship lost: its day and month, the stop and body at its time, the ship, the reason as a fixed word, the run at
    /// work then, the claim's fee, the contracts failed with it and what they would usually have paid, the cost and
    /// whether every part of it is known.
    /// </summary>
    public const string Losses =
        "CREATE TEMP VIEW losses AS SELECT number AS loss, day, month, stop, body, ship, reason, run, claim AS claim_auec, " +
        "failed AS failed_count, usual_lost AS usual_reward_lost_auec, cost AS cost_auec, complete AS cost_complete " +
        "FROM history.losses";

    /// <summary>
    /// Each ship's month: its closed runs and their profit, its running costs in all and outside runs, the profit after
    /// the costs outside runs too, and the hours it was flown, as the ledger's earnings by ship and running costs give them.
    /// </summary>
    public const string ShipMonths =
        "CREATE TEMP VIEW ship_months AS SELECT ship, month, runs AS run_count, profit AS profit_auec, running_costs AS running_costs_auec, " +
        "outside_runs AS running_costs_outside_runs_auec, profit_after AS profit_after_running_costs_auec, flown AS flown_hours, " +
        "outcome, outcome_after AS outcome_after_running_costs " +
        "FROM history.ship_months";

    /// <summary>
    /// Each route one way, by ship: its legs in the fuel figures, those spoiled, and the median and quartiles of a leg's
    /// hydrogen, given only over four legs or more, as the ledger gives them.
    /// </summary>
    public const string Routes =
        "CREATE TEMP VIEW routes AS SELECT ship, from_stop, to_stop, legs AS leg_count, spoiled AS spoiled_count, " +
        "usual AS usual_hydrogen_share, low AS low_hydrogen_share, high AS high_hydrogen_share " +
        "FROM history.routes";

    /// <summary>The runs still open, with their activity, faction, start, costs so far and age in days.</summary>
    public const string OpenRuns =
        "CREATE TEMP VIEW open_runs AS SELECT activity, faction, difficulty, started, costs AS costs_auec, age AS age_days " +
        "FROM history.open_runs";

    /// <summary>What the figures leave out: the open runs and their costs, what is kept apart, and the entries waiting for a label.</summary>
    public const string Books =
        "CREATE TEMP VIEW books AS SELECT open_runs AS open_run_count, open_costs AS open_costs_auec, apart_spent AS kept_apart_spent_auec, " +
        "apart_income AS kept_apart_income_auec, unlabelled AS unlabelled_count " +
        "FROM history.books";

    /// <summary>
    /// Each place with what it is on, its body and system, one row for each of its services, or one with no service for
    /// a place that has none.
    /// </summary>
    public const string Places =
        "CREATE TEMP VIEW places AS SELECT p.name AS place, p.kind, o.name AS on_place, p.body, p.system, p.description, s.service " +
        "FROM universe.places p " +
        "LEFT JOIN universe.places o ON o.number = p.on_place " +
        "LEFT JOIN universe.place_services s ON s.place = p.number";

    /// <summary>
    /// Where the player is, the ship, its fuels as shares, the quantum target, whether it has landed, the jurisdiction
    /// last entered, and whether the charts may be out of date: one row while any is known. Never the vitals, which only
    /// <c>player_now</c> holds (DATA-23), nor the seat or role.
    /// </summary>
    public const string Now =
        "CREATE TEMP VIEW now AS SELECT place, body, system, ship, hydrogen AS hydrogen_share, quantum AS quantum_share, target, landed, jurisdiction, charts_dated " +
        "FROM now.state";

    /// <summary>
    /// The fuel for the trip from where the player is to the quantum target: a row for each fuel with a leg of the route
    /// in this ship, with the ship, both stops and the fuel, the legs, the usual and the most a leg used (the usual from
    /// three legs), what is in the tank, whether the fuel is <c>enough</c> as a word, and after each what would be left or,
    /// where the tank would run dry, what it would be short by, so that no figure is below 0% (docs/voice-llm-readings.md
    /// "A Reading Whose Sign Matters"). With no fuel's leg, one row whose <c>reason</c> says why there is none. A row per
    /// fuel, so that a fuel with no figure is never a row of nulls the model reasons over (#517).
    /// </summary>
    public const string TripFuel =
        "CREATE TEMP VIEW trip_fuel AS SELECT ship, from_stop, to_stop, fuel, reason, enough, legs AS leg_count, usual AS usual_share, " +
        "most AS most_share, in_tank AS in_tank_share, left_after_usual AS left_after_usual_share, left_after_most AS left_after_most_share, " +
        "short_after_usual AS short_after_usual_share, short_after_most AS short_after_most_share " +
        "FROM now.trip_fuel";

    /// <summary>
    /// How the player is doing: one row of the character, banded as the state note is, each vital with its band, none
    /// while nothing can be read, with the minutes since the crime stat last rose and the last wound seen. The only view of
    /// the vitals, the crime stat and the wound (DATA-23).
    /// </summary>
    public const string PlayerNow =
        "CREATE TEMP VIEW player_now AS SELECT health AS health_share, health_band, oxygen AS oxygen_share, oxygen_band, " +
        "food AS food_share, food_band, drink AS drink_share, drink_band, body_temperature, body_temperature_band, " +
        "heart_rate, heart_rate_band, breathable, outside_temperature, crime_stat, crime_stat_raised_minutes, wound, wound_minutes FROM now.player";

    /// <summary>The ship the player sits in, one row with its states, bands and how long its hydrogen lasts at this burn; none with no ship seated.</summary>
    public const string ShipNow =
        "CREATE TEMP VIEW ship_now AS SELECT ship, power, shield_power, gear, vtol, landed, hydrogen AS hydrogen_share, " +
        "quantum AS quantum_share, hydrogen_lasts, decoys, noise, hull AS hull_share, hull_band, shields AS shields_share, " +
        "shields_band, warning_count, warning_band FROM now.ship";

    /// <summary>Each warning light lit on the ship, its system's word and its level.</summary>
    public const string WarningsNow = "CREATE TEMP VIEW warnings_now AS SELECT light, level FROM now.warnings";

    /// <summary>
    /// Each contract the player is on, as this run of the game shows it: its faction, its difficulty, the minutes since
    /// it was taken, and the game's text about the faction, joined by its name from the one faction of that name the
    /// extraction gives a text, so that a contract is one row (docs/crew-member-query.md "The Views"). A contract taken
    /// in an earlier run of the game is not in it.
    /// </summary>
    public const string ContractsNow =
        "CREATE TEMP VIEW contracts_now AS SELECT c.faction, c.difficulty, c.minutes_since_taken, f.description AS faction_description " +
        "FROM now.contracts c LEFT JOIN universe.factions f ON f.name = c.faction AND f.description IS NOT NULL";

    /// <summary>
    /// Each fixed phrase, the category and name the key-bindings screen shows its action under, whether it has a key,
    /// and whether that is from the player's bindings or the defaults, so that "which commands need a key" is answered
    /// with where to bind each (#710).
    /// </summary>
    public const string Commands =
        "CREATE TEMP VIEW commands AS SELECT phrase, category, action, bound, bindings FROM now.commands";

    /// <summary>
    /// Each kept ship record (docs/crew-member-query.md "The Universe's Views"): the ship as the ledger speaks it, its
    /// display name, whether it is the stock record of its name, its kind, maker, career, role and crew, and its cargo,
    /// ore hold, tanks, shields, power, cooling and quantum drive's speed, summed over its stock loadout; and the game's
    /// text about it.
    /// </summary>
    public const string Ships =
        "CREATE TEMP VIEW ships AS SELECT ship, name, stock, kind, manufacturer, career, role, crew_count, cargo_scu, ore_scu, " +
        "hydrogen_scu, quantum_fuel_scu, shield_points, shield_regen_points_per_second, power_segments, coolant_units, " +
        "quantum_speed_km_per_second, description FROM universe.ships";

    /// <summary>What each ship carries stock, grouped by item: the item's name, type, size, grade and class, and how many.</summary>
    public const string StockLoadouts =
        "CREATE TEMP VIEW stock_loadouts AS SELECT s.ship, i.name AS item, i.type, i.size, i.grade, i.class, count(*) AS item_count " +
        "FROM universe.ship_loadouts l " +
        "JOIN universe.ships s ON s.class = l.ship " +
        "JOIN universe.items i ON i.item = l.item " +
        "GROUP BY l.ship, l.item";

    /// <summary>
    /// Each ship component with its stats, named as in <c>ships</c> where a ship sums them, so that a ship's stock figure
    /// and a component's compare column by column.
    /// </summary>
    public const string Components =
        "CREATE TEMP VIEW components AS SELECT i.name AS component, i.type, i.size, i.grade, i.class, i.manufacturer, " +
        "c.power_segments, c.power_draw_segments, c.shield_points, c.shield_regen_points_per_second, c.shield_downed_delay_seconds, " +
        "c.shield_damaged_delay_seconds, c.coolant_units, c.quantum_speed_km_per_second, c.spool_seconds, c.cooldown_seconds, c.capacity_scu " +
        "FROM universe.components c " +
        "JOIN universe.items i ON i.item = c.item";

    /// <summary>Each item a player can hold, and the blueprints that make it: 0 means none does, never that a shop sells it.</summary>
    public const string Items =
        "CREATE TEMP VIEW items AS SELECT i.name AS item, i.type, i.size, i.grade, i.class, i.manufacturer, " +
        "(SELECT count(*) FROM universe.blueprints b WHERE b.item = i.item) AS blueprint_count " +
        "FROM universe.items i";

    /// <summary>
    /// Each blueprint by what it makes: the item's name, type, size, grade and class, its craft time, whether every player
    /// has it, and the released contracts whose pools hold it. 0 with <c>default_blueprint</c> <c>no</c> is a blueprint
    /// whose way to get is not known.
    /// </summary>
    public const string Blueprints =
        "CREATE TEMP VIEW blueprints AS SELECT i.name AS item, i.type, i.size, i.grade, i.class, b.craft_minutes, b.default_blueprint, " +
        "(SELECT count(DISTINCT cp.contract) FROM universe.blueprint_pools bp JOIN universe.contract_pools cp ON cp.pool = bp.pool " +
        "WHERE bp.blueprint = b.blueprint) AS contract_count " +
        "FROM universe.blueprints b " +
        "JOIN universe.items i ON i.item = b.item";

    /// <summary>
    /// Each material of a blueprint's recipe, by what the blueprint makes: its slot, the refined resource's name or the
    /// item's, its amount or count, the least quality it takes, and how many of a choice are taken.
    /// </summary>
    public const string RecipeParts =
        "CREATE TEMP VIEW recipe_parts AS SELECT i.name AS item, r.slot, res.name AS resource, p.name AS part, r.amount_scu, " +
        "r.item_count AS part_count, r.least_quality, r.pick_count " +
        "FROM universe.recipe_parts r " +
        "JOIN universe.blueprints b ON b.blueprint = r.blueprint " +
        "JOIN universe.items i ON i.item = b.item " +
        "LEFT JOIN universe.resources res ON res.resource = r.resource " +
        "LEFT JOIN universe.items p ON p.item = r.item";

    // A contract's faction, ladder and range of standings by their names, and each system of its area, a contract
    // repeated for each: an area's places joined to their systems once, so that a contract in one system is one row.
    private const string ContractJoins =
        "LEFT JOIN universe.factions f ON f.faction = c.faction " +
        "LEFT JOIN universe.ladders l ON l.ladder = c.ladder " +
        "LEFT JOIN universe.standings lo ON lo.ladder = c.ladder AND lo.standing = c.min_standing " +
        "LEFT JOIN universe.standings hi ON hi.ladder = c.ladder AND hi.standing = c.max_standing " +
        "LEFT JOIN (SELECT DISTINCT ca.contract, p.system FROM universe.contract_areas ca " +
        "JOIN universe.areas a ON a.area = ca.area " +
        "JOIN universe.places p ON p.record = a.place) s ON s.contract = c.id";

    /// <summary>
    /// Who gives a blueprint: each released contract whose pools hold it, its title, kind, faction, ladder, range of
    /// standings and the reputation each needs, each system of its area, and the chance the contract gives the pool,
    /// never that the blueprint is drawn from it. Each distinct row once.
    /// </summary>
    public const string BlueprintSources =
        "CREATE TEMP VIEW blueprint_sources AS SELECT DISTINCT i.name AS item, c.title AS contract, c.kind, f.name AS faction, " +
        "l.name AS ladder, lo.name AS min_standing, lo.min_reputation, hi.name AS max_standing, hi.min_reputation AS max_reputation, " +
        "s.system, cp.pool_chance_share " +
        "FROM universe.blueprints b " +
        "JOIN universe.items i ON i.item = b.item " +
        "JOIN universe.blueprint_pools bp ON bp.blueprint = b.blueprint " +
        "JOIN universe.contract_pools cp ON cp.pool = bp.pool " +
        "JOIN universe.contracts c ON c.id = cp.contract " +
        ContractJoins;

    /// <summary>
    /// Each released contract, once for each system of its area, null where it names none: its title, kind, faction,
    /// ladder, range of standings and the reputation each needs, the reputation it gives (0 for none, null where it is
    /// calculated), and the blueprint pools it gives.
    /// </summary>
    public const string Contracts =
        "CREATE TEMP VIEW contracts AS SELECT c.title AS contract, c.kind, f.name AS faction, l.name AS ladder, lo.name AS min_standing, " +
        "lo.min_reputation, hi.name AS max_standing, hi.min_reputation AS max_reputation, c.gives_reputation, c.reputation_outcome, " +
        "(SELECT count(*) FROM universe.contract_pools cp WHERE cp.contract = c.id) AS blueprint_pool_count, s.system " +
        "FROM universe.contracts c " +
        ContractJoins;

    /// <summary>Each faction's ladders that its released contracts use, each standing in order and the reputation it needs.</summary>
    public const string Standings =
        "CREATE TEMP VIEW standings AS SELECT f.name AS faction, l.name AS ladder, s.name AS standing, s.min_reputation " +
        "FROM (SELECT DISTINCT faction, ladder FROM universe.contracts) u " +
        "JOIN universe.factions f ON f.faction = u.faction " +
        "JOIN universe.ladders l ON l.ladder = u.ladder " +
        "JOIN universe.standings s ON s.ladder = u.ladder " +
        "ORDER BY f.name, l.name, s.min_reputation";

    /// <summary>
    /// Where a resource is found: the refined resource's name (null for a gem), the ore's, each place a provider is tied
    /// to with its body and system, who mines it there, the rock, and the ore's least and greatest share of the rock. A
    /// provider tied to no place gives no row. The rock's share within its group at a place is left out, since the model
    /// compared it across places, and where a resource is best across places is not known (#495). Without it, two
    /// providers at one place that hold the same rock would give the same row twice, so the rows are distinct.
    /// </summary>
    public const string ResourceSites =
        "CREATE TEMP VIEW resource_sites AS SELECT DISTINCT rf.name AS resource, o.name AS ore, p.name AS place, p.body, p.system, pr.mined_by, " +
        "rk.name AS rock, rp.least_share, rp.most_share " +
        "FROM universe.rock_parts rp " +
        "JOIN universe.resources o ON o.resource = rp.ore " +
        "LEFT JOIN universe.resources rf ON rf.resource = o.refined " +
        "JOIN universe.rocks rk ON rk.rock = rp.rock " +
        "JOIN universe.provider_rocks pr ON pr.rock = rp.rock " +
        "JOIN universe.provider_places pp ON pp.provider = pr.provider " +
        "JOIN universe.places p ON p.record = pp.place";

    /// <summary>Each refining method by its name, and the game's words for its speed and yield.</summary>
    public const string RefiningMethods =
        "CREATE TEMP VIEW refining_methods AS SELECT name AS method, speed, yield FROM universe.refining_methods";

    /// <summary>The views, as SQL that creates each as a temporary view on the query's connection.</summary>
    public static IReadOnlyList<string> All { get; } = [Runs, Legs, Stops, RunningCosts, Purchases, Losses, ShipMonths, Routes, OpenRuns, Books, Places, Now, TripFuel, PlayerNow, ShipNow, WarningsNow, ContractsNow, Commands, Ships, StockLoadouts, Components, Items, Blueprints, RecipeParts, BlueprintSources, Contracts, Standings, ResourceSites, RefiningMethods];

    /// <summary>The views' names, the only tables a query may name.</summary>
    public static IReadOnlyList<string> Names { get; } = ["runs", "legs", "stops", "running_costs", "purchases", "losses", "ship_months", "routes", "open_runs", "books", "places", "now", "trip_fuel", "player_now", "ship_now", "warnings_now", "contracts_now", "commands", "ships", "stock_loadouts", "components", "items", "blueprints", "recipe_parts", "blueprint_sources", "contracts", "standings", "resource_sites", "refining_methods"];

    /// <summary>
    /// Each view's columns by its name, in the view's order, read from its SQL in <see cref="All"/>, so that a query's
    /// error for a missing column can name the columns its view has (<c>StoreQueryTool</c>, #656). Built at its first
    /// read, so that a view the parse can't read fails only that error, never the views.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ViewColumns =>
        _viewColumns ??= All.ToDictionary(ViewName, SelectedColumns, StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, IReadOnlyList<string>>? _viewColumns;

    /// <summary>The view's name in its <c>CREATE TEMP VIEW</c>.</summary>
    private static string ViewName(string sql)
    {
        const string Create = "CREATE TEMP VIEW ";
        return sql[Create.Length..sql.IndexOf(" AS SELECT ", StringComparison.Ordinal)];
    }

    /// <summary>
    /// The names of a view's columns: its select's columns, split at the commas outside brackets up to the first
    /// <c>FROM</c> outside them, each named by its alias, or by the table's column it reads where it has none.
    /// </summary>
    private static IReadOnlyList<string> SelectedColumns(string sql)
    {
        const string Select = " AS SELECT ";
        const string Distinct = "DISTINCT ";
        const string From = " FROM ";
        var start = sql.IndexOf(Select, StringComparison.Ordinal) + Select.Length;
        if (sql.AsSpan(start).StartsWith(Distinct, StringComparison.Ordinal))
        {
            start += Distinct.Length;
        }

        var columns = new List<string>();
        var depth = 0;
        var from = start;
        for (var i = start; i < sql.Length; i++)
        {
            switch (sql[i])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    columns.Add(ColumnName(sql[from..i]));
                    from = i + 1;
                    break;
                case ' ' when depth == 0 && sql.AsSpan(i).StartsWith(From, StringComparison.Ordinal):
                    columns.Add(ColumnName(sql[from..i]));
                    return columns;
            }
        }

        throw new InvalidOperationException("A view's SQL has no FROM.");
    }

    // A column's alias after its last AS, or the column a qualified name reads.
    private static string ColumnName(string column)
    {
        var text = column.Trim();
        var alias = text.LastIndexOf(" AS ", StringComparison.Ordinal);
        return alias >= 0 ? text[(alias + 4)..] : text[(text.LastIndexOf('.') + 1)..];
    }

    /// <summary>
    /// Every table's column the views read, as <c>schema.table.column</c>, each with its kind in
    /// <see cref="StoreTables.Kinds"/>: the only columns the query's authorizer lets a view read (docs/crew-member-query.md "The Query"). Each is a
    /// column a view shows, or a key of the universe's that a view joins on: a place's number or a game's record. A query can read such a key through a
    /// common table expression named as a view, since SQLite names one as it names a view, so a key a view joins on but
    /// doesn't show is only ever the game's data, never the player's.
    /// </summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        "history.runs.number", "history.runs.activity", "history.runs.ship", "history.runs.faction", "history.runs.difficulty", "history.runs.day",
        "history.runs.month", "history.runs.stop", "history.runs.body", "history.runs.profit", "history.runs.hours",
        "history.runs.running_costs", "history.runs.rate", "history.runs.kills", "history.runs.outcome",
        "history.legs.number", "history.legs.ship", "history.legs.from_stop", "history.legs.from_body", "history.legs.to_stop",
        "history.legs.to_body", "history.legs.day", "history.legs.month", "history.legs.hydrogen", "history.legs.quantum",
        "history.legs.spoiled", "history.legs.version",
        "history.stops.leg", "history.stops.stop", "history.stops.body", "history.stops.ship", "history.stops.day",
        "history.stops.month",
        "history.running_costs.ship", "history.running_costs.stop", "history.running_costs.body", "history.running_costs.kind",
        "history.running_costs.amount", "history.running_costs.day", "history.running_costs.month", "history.running_costs.against_run",
        "history.purchases.day", "history.purchases.month", "history.purchases.stop", "history.purchases.body", "history.purchases.shop",
        "history.purchases.item_class", "history.purchases.quantity", "history.purchases.price",
        "history.losses.number", "history.losses.day", "history.losses.month", "history.losses.stop", "history.losses.body", "history.losses.ship",
        "history.losses.reason", "history.losses.run", "history.losses.claim", "history.losses.failed", "history.losses.usual_lost",
        "history.losses.cost", "history.losses.complete",
        "history.ship_months.ship", "history.ship_months.month", "history.ship_months.runs", "history.ship_months.profit",
        "history.ship_months.running_costs", "history.ship_months.outside_runs", "history.ship_months.profit_after", "history.ship_months.flown", "history.ship_months.outcome", "history.ship_months.outcome_after",
        "history.routes.ship", "history.routes.from_stop", "history.routes.to_stop", "history.routes.legs", "history.routes.spoiled",
        "history.routes.usual", "history.routes.low", "history.routes.high",
        "history.open_runs.activity", "history.open_runs.faction", "history.open_runs.difficulty", "history.open_runs.started", "history.open_runs.costs", "history.open_runs.age",
        "history.books.open_runs", "history.books.open_costs", "history.books.apart_spent", "history.books.apart_income", "history.books.unlabelled",
        "universe.places.number", "universe.places.name", "universe.places.kind", "universe.places.on_place",
        "universe.places.body", "universe.places.system", "universe.places.description",
        "universe.place_services.place", "universe.place_services.service",
        "now.state.place", "now.state.body", "now.state.system", "now.state.ship", "now.state.hydrogen", "now.state.quantum",
        "now.state.target", "now.state.landed", "now.state.jurisdiction", "now.state.charts_dated",
        "now.trip_fuel.ship", "now.trip_fuel.from_stop", "now.trip_fuel.to_stop", "now.trip_fuel.fuel", "now.trip_fuel.reason",
        "now.trip_fuel.enough", "now.trip_fuel.legs", "now.trip_fuel.usual", "now.trip_fuel.most", "now.trip_fuel.in_tank",
        "now.trip_fuel.left_after_usual", "now.trip_fuel.left_after_most", "now.trip_fuel.short_after_usual", "now.trip_fuel.short_after_most",
        "now.player.health", "now.player.health_band", "now.player.oxygen", "now.player.oxygen_band", "now.player.food", "now.player.food_band",
        "now.player.drink", "now.player.drink_band", "now.player.body_temperature", "now.player.body_temperature_band",
        "now.player.heart_rate", "now.player.heart_rate_band", "now.player.breathable", "now.player.outside_temperature", "now.player.crime_stat",
        "now.player.crime_stat_raised_minutes", "now.player.wound", "now.player.wound_minutes",
        "now.ship.ship", "now.ship.power", "now.ship.shield_power", "now.ship.gear", "now.ship.vtol", "now.ship.landed",
        "now.ship.hydrogen", "now.ship.quantum", "now.ship.hydrogen_lasts", "now.ship.decoys", "now.ship.noise",
        "now.ship.hull", "now.ship.hull_band", "now.ship.shields", "now.ship.shields_band", "now.ship.warning_count", "now.ship.warning_band",
        "now.warnings.light", "now.warnings.level",
        "now.contracts.faction", "now.contracts.difficulty", "now.contracts.minutes_since_taken",
        "now.commands.phrase", "now.commands.category", "now.commands.action", "now.commands.bound", "now.commands.bindings",
        "universe.ships.class", "universe.ships.ship", "universe.ships.name", "universe.ships.stock", "universe.ships.kind",
        "universe.ships.manufacturer", "universe.ships.career", "universe.ships.role", "universe.ships.crew_count",
        "universe.ships.cargo_scu", "universe.ships.ore_scu", "universe.ships.hydrogen_scu", "universe.ships.quantum_fuel_scu",
        "universe.ships.shield_points", "universe.ships.shield_regen_points_per_second", "universe.ships.power_segments",
        "universe.ships.coolant_units", "universe.ships.quantum_speed_km_per_second", "universe.ships.description",
        "universe.ship_loadouts.ship", "universe.ship_loadouts.item",
        "universe.items.item", "universe.items.name", "universe.items.type", "universe.items.size", "universe.items.grade",
        "universe.items.class", "universe.items.manufacturer",
        "universe.components.item", "universe.components.power_segments", "universe.components.power_draw_segments",
        "universe.components.shield_points", "universe.components.shield_regen_points_per_second",
        "universe.components.shield_downed_delay_seconds", "universe.components.shield_damaged_delay_seconds",
        "universe.components.coolant_units", "universe.components.quantum_speed_km_per_second", "universe.components.spool_seconds",
        "universe.components.cooldown_seconds", "universe.components.capacity_scu",
        "universe.blueprints.item", "universe.blueprints.blueprint", "universe.blueprints.craft_minutes", "universe.blueprints.default_blueprint",
        "universe.recipe_parts.blueprint", "universe.recipe_parts.slot", "universe.recipe_parts.resource", "universe.recipe_parts.item",
        "universe.recipe_parts.amount_scu", "universe.recipe_parts.item_count", "universe.recipe_parts.least_quality", "universe.recipe_parts.pick_count",
        "universe.resources.resource", "universe.resources.name", "universe.resources.refined",
        "universe.blueprint_pools.pool", "universe.blueprint_pools.blueprint",
        "universe.contract_pools.contract", "universe.contract_pools.pool", "universe.contract_pools.pool_chance_share",
        "universe.contracts.id", "universe.contracts.title", "universe.contracts.kind", "universe.contracts.faction", "universe.contracts.ladder",
        "universe.contracts.min_standing", "universe.contracts.max_standing", "universe.contracts.gives_reputation", "universe.contracts.reputation_outcome",
        "universe.factions.faction", "universe.factions.name", "universe.factions.description", "universe.ladders.ladder", "universe.ladders.name",
        "universe.standings.ladder", "universe.standings.standing", "universe.standings.name", "universe.standings.min_reputation",
        "universe.contract_areas.contract", "universe.contract_areas.area", "universe.areas.area", "universe.areas.place", "universe.places.record",
        "universe.rock_parts.rock", "universe.rock_parts.ore", "universe.rock_parts.least_share", "universe.rock_parts.most_share",
        "universe.rocks.rock", "universe.rocks.name",
        "universe.provider_rocks.provider", "universe.provider_rocks.mined_by", "universe.provider_rocks.rock",
        "universe.provider_places.provider", "universe.provider_places.place",
        "universe.refining_methods.name", "universe.refining_methods.speed", "universe.refining_methods.yield",
    ];

    /// <summary>
    /// The functions a query may call: the aggregates and a few of SQLite's own for filtering, with the median SQLite's
    /// own, and <c>pooled_rate</c> and <c>percentile_cont</c>, which gives null under four values, the connection's
    /// (docs/crew-member-query.md, <c>QueryConnection</c>).
    /// </summary>
    public static IReadOnlyList<string> Functions { get; } =
        [.. AggregateNames, "coalesce", "ifnull", "lower", "upper", "like", "abs", "date"];

    /// <summary>
    /// The aggregates of <see cref="Functions"/>, which fold a query's rows into one with no <c>GROUP BY</c>
    /// (<c>StoreQueryTool</c>, #663); <c>min</c> and <c>max</c> only with one argument. Every other function is a scalar.
    /// </summary>
    public static IReadOnlySet<string> Aggregates { get; } = new HashSet<string>(AggregateNames, StringComparer.OrdinalIgnoreCase);

    private static string[] AggregateNames => ["count", "sum", "total", "min", "max", "avg", "median", "percentile_cont", "pooled_rate", "net_auec", "net_outcome"];

    /// <summary>
    /// The functions that give a fixed word, so that a computed column that is one call of one leaves as a word and not
    /// as refused text (docs/crew-member-query.md "The Views"): <c>net_outcome</c>, the word for a net profit.
    /// </summary>
    public static IReadOnlySet<string> WordFunctions { get; } = new HashSet<string>(["net_outcome"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The tables' columns a view reads as quartiles, as <c>schema.table.column</c>: <c>routes</c>' low and high, so that
    /// a result holding one says its spread in words (<c>StoreQueryTool.MiddleHalf</c>).
    /// </summary>
    public static IReadOnlySet<string> QuartileColumns { get; } = new HashSet<string>(["history.routes.low", "history.routes.high"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The endings of a computed column's name and the unit each gives, an ending before any that ends it
    /// (<c>points_per_second</c> before <c>points</c>), so that a computed figure is
    /// rounded by its name (docs/crew-member-query.md); a name that is only the ending, such as <c>count</c>, counts too.
    /// </summary>
    public static IReadOnlyList<(string Ending, StoreUnit Unit)> Endings { get; } =
    [
        ("points_per_second", StoreUnit.Points),
        ("km_per_second", StoreUnit.KilometresPerSecond),
        ("per_hour", StoreUnit.Aeuc),
        ("segments", StoreUnit.Count),
        ("seconds", StoreUnit.Seconds),
        ("minutes", StoreUnit.Minutes),
        ("times", StoreUnit.Times),
        ("quality", StoreUnit.Count),
        ("reputation", StoreUnit.Count),
        ("points", StoreUnit.Points),
        ("units", StoreUnit.Points),
        ("auec", StoreUnit.Aeuc),
        ("hours", StoreUnit.Hours),
        ("share", StoreUnit.Share),
        ("count", StoreUnit.Count),
        ("days", StoreUnit.Count),
        ("size", StoreUnit.Count),
        ("scu", StoreUnit.Scu),
        ("km", StoreUnit.Kilometres),
    ];

    /// <summary>The unit a computed column's name gives by its ending, or null for a name with none of <see cref="Endings"/>.</summary>
    public static StoreUnit? UnitOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var (ending, unit) in Endings)
        {
            if (name.Equals(ending, StringComparison.OrdinalIgnoreCase) || name.EndsWith("_" + ending, StringComparison.OrdinalIgnoreCase))
            {
                return unit;
            }
        }

        return null;
    }

    /// <summary>
    /// Opens the query's guarded connection on the store's <paramref name="databases"/>, each attached read-only by its
    /// schema, with the views created over them and the app's <paramref name="scalars"/> registered: the places'
    /// functions, which the app builds from the store of places it holds.
    /// </summary>
    /// <exception cref="Mags.Store.Sqlite.SqliteException">A database can't be attached, a view doesn't compile, or a setting didn't hold.</exception>
    public static QueryConnection Open(IReadOnlyList<(string Schema, string Uri)> databases, IReadOnlyList<QueryFunction>? scalars = null) =>
        QueryConnection.Open(":memory:", databases, All, Names, Columns, Functions, scalars);
}
