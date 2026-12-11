using System.Text;
using Mags.GameData.DataForge;
using Mags.GameData.Extraction;
using Mags.Tests.GameData.DataForge;
using static Mags.Tests.GameData.DataForge.TestDataForge;

namespace Mags.Tests.GameData.Extraction;

/// <summary>
/// A made-up DataForge database of vehicle, item, blueprint, resource and pool records, laid out as the game's are
/// (docs/universe-store.md "Ships", "Items and Components", "Blueprints"), and the English text that names them, with no
/// bytes from the game (DEV-7).
/// </summary>
internal sealed class TestShips
{
    private static readonly Ptr None = new(-1, 0);

    private readonly TestDataForge _db;
    private readonly StringBuilder _text = new();
    private readonly int _entity;
    private readonly int _attach;
    private readonly int _vehicle;
    private readonly int _manufacturer;
    private readonly int _inventory;
    private readonly int _inventoryParams;
    private readonly int _standard;
    private readonly int _centi;
    private readonly int _resources;
    private readonly int _entry;
    private readonly int _manual;
    private readonly int _file;
    private readonly int _defaultLoadout;
    private readonly Guid _inert;
    private readonly Guid _ice;
    private readonly int _purchasable;
    private readonly int _segmentUnit;
    private readonly int _standardUnit;
    private readonly int _microUnit;
    private readonly int _generation;
    private readonly int _consumption;
    private readonly int _state;
    private readonly int _resourceParams;
    private readonly int _shield;
    private readonly int _drive;
    private readonly int _creation;
    private readonly int _otherProcess;
    private readonly int _blueprint;
    private readonly int _blueprintRecord;
    private readonly int _resourceType;
    private readonly int _time;
    private readonly int _costs;
    private readonly int _recipe;
    private readonly int _tier;
    private readonly int _select;
    private readonly int _resourceCost;
    private readonly int _itemCost;
    private readonly int _reward;
    private readonly int _pool;
    private readonly int _whitelist;
    private readonly int _global;

    /// <param name="db">The database to add the records to, such as a made-up channel's; a new one when null.</param>
    public TestShips(TestDataForge? db = null)
    {
        _db = db ?? new TestDataForge();
        var localization = _db.Struct("SCItemLocalization", -1, new Field("Name", LocaleType), new Field("Description", LocaleType));
        var itemDefinition = _db.Struct(
            "SItemDefinition",
            -1,
            new Field("Type", EnumChoiceType),
            new Field("SubType", EnumChoiceType),
            new Field("Size", Int32Type),
            new Field("Grade", Int32Type),
            new Field("Manufacturer", ReferenceType),
            new Field("Localization", ClassType, Struct: localization));
        _attach = _db.Struct("SAttachableComponentParams", -1, new Field("AttachDef", ClassType, Struct: itemDefinition));
        _vehicle = _db.Struct(
            "VehicleComponentParams",
            -1,
            new Field("manufacturer", ReferenceType),
            new Field("crewSize", Int32Type),
            new Field("vehicleName", LocaleType),
            new Field("vehicleCareer", LocaleType),
            new Field("vehicleRole", LocaleType),
            new Field("vehicleDescription", LocaleType));
        _manufacturer = _db.Struct("SCItemManufacturer", -1, new Field("Localization", ClassType, Struct: localization));
        var vec3 = _db.Struct("Vec3", -1, new Field("x", SingleType), new Field("y", SingleType), new Field("z", SingleType));
        _inventory = _db.Struct("InventoryContainer", -1, new Field("interiorDimensions", ClassType, Struct: vec3));
        _inventoryParams = _db.Struct("SCItemInventoryContainerComponentParams", -1, new Field("containerParams", ReferenceType));
        _standard = _db.Struct("SStandardCargoUnit", -1, new Field("standardCargoUnits", SingleType));
        _centi = _db.Struct("SCentiCargoUnit", -1, new Field("centiSCU", Int32Type));
        var resourceType = _resourceType = _db.Struct("ResourceType", -1, new Field("displayName", LocaleType), new Field("refinedVersion", ReferenceType));
        _resources = _db.Struct(
            "ResourceContainer",
            -1,
            new Field("capacity", StrongPointerType, Struct: _standard),
            new Field("inclusiveResources", ReferenceType, IsArray: true));
        // A pointer's own value names the struct it points to, so the entry's nested loadout needs no struct of its own here.
        _entry = _db.Struct(
            "SItemPortLoadoutEntryParams",
            -1,
            new Field("itemPortName", StringType),
            new Field("entityClassName", StringType),
            new Field("entityClassReference", ReferenceType),
            new Field("loadout", StrongPointerType));
        _manual = _db.Struct("SItemPortLoadoutManualParams", -1, new Field("entries", ClassType, IsArray: true, Struct: _entry));
        _file = _db.Struct("SItemPortLoadoutXMLParams", -1, new Field("loadoutPath", StringType));
        _defaultLoadout = _db.Struct("SEntityComponentDefaultLoadoutParams", -1, new Field("loadout", StrongPointerType, Struct: _manual));
        _entity = _db.Struct("EntityClassDefinition", -1, new Field("Components", StrongPointerType, IsArray: true));
        _inert = _db.Record("ResourceType.InertMaterials", resourceType, _db.Instance(resourceType, "@inert", new Ref(Guid.Empty)));
        _ice = _db.Record("ResourceType.Raw_Ice", resourceType, _db.Instance(resourceType, "@ice", new Ref(Guid.Empty)));
        _purchasable = _db.Struct("SCItemPurchasableParams", -1, new Field("displayType", StringType));
        _segmentUnit = _db.Struct("SPowerSegmentResourceUnit", -1, new Field("units", Int32Type));
        _standardUnit = _db.Struct("SStandardResourceUnit", -1, new Field("standardResourceUnits", SingleType));
        _microUnit = _db.Struct("SMicroResourceUnit", -1, new Field("microResourceUnits", Int32Type));
        var amount = _db.Struct("ItemResourceDeltaAmount", -1, new Field("resource", EnumChoiceType), new Field("resourceAmountPerSecond", StrongPointerType));
        _generation = _db.Struct("ItemResourceDeltaGeneration", -1, new Field("generation", ClassType, Struct: amount));
        _consumption = _db.Struct("ItemResourceDeltaConsumption", -1, new Field("consumption", ClassType, Struct: amount));
        _state = _db.Struct("ItemResourceState", -1, new Field("name", StringType), new Field("deltas", StrongPointerType, IsArray: true));
        _resourceParams = _db.Struct("ItemResourceComponentParams", -1, new Field("states", ClassType, IsArray: true, Struct: _state));
        _shield = _db.Struct(
            "SCItemShieldGeneratorParams",
            -1,
            new Field("MaxShieldHealth", SingleType),
            new Field("MaxShieldRegen", SingleType),
            new Field("DownedRegenDelay", SingleType),
            new Field("DamagedRegenDelay", SingleType));
        var driveParams = _db.Struct("SQuantumDriveParams", -1, new Field("driveSpeed", SingleType), new Field("spoolUpTime", SingleType), new Field("cooldownTime", SingleType));
        _drive = _db.Struct("SCItemQuantumDriveParams", -1, new Field("params", ClassType, Struct: driveParams));
        _creation = _db.Struct("CraftingProcess_Creation", -1, new Field("entityClass", ReferenceType));
        _otherProcess = _db.Struct("CraftingProcess_Refining", -1, new Field("entityClass", ReferenceType));
        _blueprint = _db.Struct("CraftingBlueprint", -1, new Field("processSpecificData", StrongPointerType), new Field("tiers", StrongPointerType, IsArray: true));
        _time = _db.Struct("TimeValue_Partitioned", -1, new Field("days", Int32Type), new Field("hours", Int32Type), new Field("minutes", Int32Type), new Field("seconds", SingleType));
        _costs = _db.Struct("CraftingRecipeCosts", -1, new Field("craftTime", StrongPointerType), new Field("mandatoryCost", StrongPointerType));
        _recipe = _db.Struct("CraftingRecipe", -1, new Field("costs", StrongPointerType));
        _tier = _db.Struct("CraftingBlueprintTier", -1, new Field("recipe", StrongPointerType));
        var nameInfo = _db.Struct("CraftingNameInfo", -1, new Field("debugName", StringType), new Field("displayName", LocaleType));
        _select = _db.Struct(
            "CraftingCost_Select",
            -1,
            new Field("nameInfo", ClassType, Struct: nameInfo),
            new Field("count", Int32Type),
            new Field("options", StrongPointerType, IsArray: true));
        _resourceCost = _db.Struct("CraftingCost_Resource", -1, new Field("resource", ReferenceType), new Field("quantity", StrongPointerType), new Field("minQuality", Int32Type));
        _itemCost = _db.Struct("CraftingCost_Item", -1, new Field("entityClass", ReferenceType), new Field("quantity", Int32Type), new Field("minQuality", Int32Type));
        _reward = _db.Struct("BlueprintReward", -1, new Field("weight", SingleType), new Field("blueprintRecord", ReferenceType));
        _pool = _db.Struct("BlueprintPoolRecord", -1, new Field("blueprintRewards", ClassType, IsArray: true, Struct: _reward));
        _whitelist = _db.Struct("DefaultBlueprintSelection_Whitelist", -1, new Field("blueprintRecords", ReferenceType, IsArray: true));
        _global = _db.Struct("CraftingGlobalParams", -1, new Field("defaultBlueprintSelection", StrongPointerType));
        _blueprintRecord = _db.Struct("CraftingBlueprintRecord", -1, new Field("blueprint", StrongPointerType));
    }

    /// <summary>A port of a loadout: the item by reference, or by class, or neither for an empty port, and its own nested loadout.</summary>
    public sealed record Entry(Guid? Reference = null, string ClassName = "", Entry[]? Nested = null);

    /// <summary>Adds a line of the English text.</summary>
    public TestShips Text(string key, string value)
    {
        _text.Append(key).Append('=').Append(value).Append("\r\n");
        return this;
    }

    public Guid Manufacturer(string code, string name)
    {
        Text($"manufacturer_Name{code}", name);
        return _db.Record($"SCItemManufacturer.{code}", _manufacturer, _db.Instance(_manufacturer, new object?[] { new object?[] { $"@manufacturer_Name{code}", "" } }));
    }

    /// <summary>
    /// An item named by <c>@item_Name&lt;class&gt;</c> when <paramref name="name"/> is given, its description by
    /// <c>@item_Desc&lt;class&gt;</c>, a shop's when <paramref name="purchasable"/>, with <paramref name="parts"/> among
    /// its components.
    /// </summary>
    public Guid NamedItem(string itemClass, string type, string? name, int size = 1, int grade = 1, Guid? maker = null, string? description = null, bool purchasable = false, params Ptr[] parts)
    {
        if (name is not null)
        {
            Text($"item_Name{itemClass}", name);
        }

        if (description is not null)
        {
            Text($"item_Desc{itemClass}", description);
        }

        var attach = new Ptr(_attach, _db.Instance(_attach, new object?[]
        {
            new object?[] { type, "UNDEFINED", size, grade, new Ref(maker ?? Guid.Empty), new object?[] { $"@item_Name{itemClass}", description is null ? "" : $"@item_Desc{itemClass}" } },
        }));
        var purchase = purchasable ? [new Ptr(_purchasable, _db.Instance(_purchasable, "shop"))] : Array.Empty<Ptr>();
        return Entity(itemClass, [attach, .. purchase, .. parts]);
    }

    /// <summary>
    /// An item's resources: an <c>Offline</c> state that generates nothing, then an <c>Online</c> state whose deltas
    /// generate or consume each resource a second, in the unit given.
    /// </summary>
    public Ptr Online(params (bool Generates, string Resource, Ptr Unit)[] deltas)
    {
        var pointers = deltas.Select(d =>
        {
            var amount = new object?[] { d.Resource, d.Unit };
            return (object?)(d.Generates
                ? new Ptr(_generation, _db.Instance(_generation, new object?[] { amount }))
                : new Ptr(_consumption, _db.Instance(_consumption, new object?[] { amount })));
        }).ToArray();
        var first = _db.Instance(_state, "Offline", Array.Empty<object?>());
        _db.Instance(_state, "Online", pointers);
        return new Ptr(_resourceParams, _db.Instance(_resourceParams, new Run(first, 2)));
    }

    /// <summary>A resource container of <paramref name="scu"/> SCU, holding nothing named.</summary>
    public Ptr Capacity(float scu) => Resources(new Ptr(_standard, _db.Instance(_standard, scu)), []);

    /// <summary>An amount in power segments.</summary>
    public Ptr Segments(int units) => new(_segmentUnit, _db.Instance(_segmentUnit, units));

    /// <summary>An amount in standard resource units.</summary>
    public Ptr StandardUnits(float units) => new(_standardUnit, _db.Instance(_standardUnit, units));

    /// <summary>An amount in millionths of a resource unit.</summary>
    public Ptr MicroUnits(int units) => new(_microUnit, _db.Instance(_microUnit, units));

    /// <summary>A shield generator's health, regeneration a second, and delays after being downed and damaged.</summary>
    public Ptr Shield(float health, float regen, float downed, float damaged) =>
        new(_shield, _db.Instance(_shield, health, regen, downed, damaged));

    /// <summary>A shield generator of a struct a patch changed, whose health is an integer.</summary>
    public Ptr ChangedShield()
    {
        var changed = _db.Struct("SCItemShieldGeneratorParams", -1, new Field("MaxShieldHealth", Int32Type));
        return new Ptr(changed, _db.Instance(changed, 6000));
    }

    /// <summary>A quantum drive's speed in m/s, spool and cooldown in seconds.</summary>
    public Ptr Drive(float metresPerSecond, float spool, float cooldown) =>
        new(_drive, _db.Instance(_drive, new object?[] { new object?[] { metresPerSecond, spool, cooldown } }));

    /// <summary>
    /// A blueprint that makes <paramref name="item"/>, or, with <paramref name="creation"/> false, one of another process,
    /// whose one tier takes <paramref name="minutes"/> and <paramref name="seconds"/> and costs <paramref name="cost"/>;
    /// with no cost, it has no tier.
    /// </summary>
    public Guid Blueprint(string name, Guid item, Ptr? cost = null, int minutes = 0, float seconds = 0, bool creation = true)
    {
        var process = creation
            ? new Ptr(_creation, _db.Instance(_creation, new Ref(item)))
            : new Ptr(_otherProcess, _db.Instance(_otherProcess, new Ref(item)));
        var tiers = Array.Empty<object?>();
        if (cost is not null)
        {
            var time = new Ptr(_time, _db.Instance(_time, 0, 0, minutes, seconds));
            var costs = new Ptr(_costs, _db.Instance(_costs, time, cost));
            var recipe = new Ptr(_recipe, _db.Instance(_recipe, costs));
            tiers = [new Ptr(_tier, _db.Instance(_tier, recipe))];
        }

        return _db.Record($"CraftingBlueprintRecord.{name}", _blueprintRecord, _db.Instance(_blueprintRecord, new Ptr(_blueprint, _db.Instance(_blueprint, process, tiers))));
    }

    /// <summary>A slot, or a choice, named by <c>@slot_&lt;name&gt;</c> when <paramref name="name"/> is given, taking <paramref name="count"/> of <paramref name="options"/>.</summary>
    public Ptr Select(string? name, int count, params Ptr[] options)
    {
        var key = name is null ? "@LOC_PLACEHOLDER" : $"@slot_{name.Replace(' ', '_')}";
        if (name is not null)
        {
            Text(key[1..], name);
        }

        return new Ptr(_select, _db.Instance(_select, new object?[] { (name ?? "ASPECTS").ToUpperInvariant(), key }, count, options.Select(o => (object?)o).ToArray()));
    }

    /// <summary>A recipe's resource: <paramref name="scu"/> SCU of <paramref name="resource"/> of at least <paramref name="quality"/>.</summary>
    public Ptr Material(Guid resource, float scu, int quality = 1) =>
        new(_resourceCost, _db.Instance(_resourceCost, new Ref(resource), new Ptr(_standard, _db.Instance(_standard, scu)), quality));

    /// <summary>A recipe's cost of a struct a patch added, which the extraction doesn't know.</summary>
    public Ptr OtherCost()
    {
        var other = _db.Struct("CraftingCost_Currency", -1, new Field("amount", Int32Type));
        return new Ptr(other, _db.Instance(other, 100));
    }

    /// <summary>A recipe's item: <paramref name="count"/> of <paramref name="item"/> of at least <paramref name="quality"/>.</summary>
    public Ptr Part(Guid item, int count, int quality = 0) =>
        new(_itemCost, _db.Instance(_itemCost, new Ref(item), count, quality));

    /// <summary>A resource, named by <c>@resource_&lt;record&gt;</c> when <paramref name="name"/> is given, refined into <paramref name="refined"/>.</summary>
    public Guid Resource(string record, string? name, Guid? refined = null)
    {
        if (name is not null)
        {
            Text($"resource_{record}", name);
        }

        return _db.Record($"ResourceType.{record}", _resourceType, _db.Instance(_resourceType, $"@resource_{record}", new Ref(refined ?? Guid.Empty)));
    }

    /// <summary>A blueprint pool holding <paramref name="blueprints"/>, each of weight 1.</summary>
    public Guid Pool(string name, params Guid[] blueprints)
    {
        var first = -1;
        foreach (var blueprint in blueprints)
        {
            var index = _db.Instance(_reward, 1f, new Ref(blueprint));
            first = first < 0 ? index : first;
        }

        return _db.Record($"BlueprintPoolRecord.{name}", _pool, _db.Instance(_pool, new Run(Math.Max(first, 0), blueprints.Length)));
    }

    /// <summary>The crafting's global parameters, naming <paramref name="blueprints"/> as every player's.</summary>
    public void Defaults(params Guid[] blueprints)
    {
        var whitelist = new Ptr(_whitelist, _db.Instance(_whitelist, new object?[] { blueprints.Select(b => (object?)new Ref(b)).ToArray() }));
        _db.Record("CraftingGlobalParams.CraftingGlobalParams", _global, _db.Instance(_global, whitelist));
    }

    /// <summary>A cargo grid whose inventory container is <paramref name="x"/> by <paramref name="y"/> by <paramref name="z"/> metres.</summary>
    public Guid Grid(string itemClass, float x, float y, float z)
    {
        var container = _db.Record($"InventoryContainer.{itemClass}", _inventory, _db.Instance(_inventory, new object?[] { new object?[] { x, y, z } }));
        return Entity(itemClass, Attach("CargoGrid"), new Ptr(_inventoryParams, _db.Instance(_inventoryParams, new Ref(container))));
    }

    /// <summary>A fuel tank of <paramref name="type"/>, <c>FuelTank</c> or <c>QuantumFuelTank</c>, of <paramref name="scu"/> SCU.</summary>
    public Guid Tank(string itemClass, string type, float scu) =>
        Entity(itemClass, Attach(type), Resources(new Ptr(_standard, _db.Instance(_standard, scu)), []));

    /// <summary>A container of <paramref name="centiScu"/> hundredths of an SCU, holding inert materials or only ice.</summary>
    public Guid Container(string itemClass, int centiScu, bool inert = true) =>
        Entity(itemClass, Attach("Container"), Resources(new Ptr(_centi, _db.Instance(_centi, centiScu)), inert ? [_ice, _inert] : [_ice]));

    /// <summary>An item of <paramref name="type"/>, with a default loadout of its own when <paramref name="loadout"/> is given.</summary>
    public Guid Item(string itemClass, string type, params Entry[] loadout) =>
        loadout.Length == 0 ? Entity(itemClass, Attach(type)) : Entity(itemClass, Attach(type), DefaultLoadout(Manual(loadout)));

    /// <summary>
    /// A vehicle, named by <c>@vehicle_Name&lt;class&gt;</c> when <paramref name="name"/> is given, with its stock loadout.
    /// Its description is <c>@vehicle_Desc&lt;class&gt;</c>, which has text only when <see cref="Text"/> gives it one.
    /// </summary>
    public Guid Ship(string shipClass, string? name, Guid maker, int crew = 1, string subType = "Vehicle_Spaceship", params Entry[] loadout) =>
        Vehicle(shipClass, name, maker, crew, subType, Manual(loadout));

    /// <summary>A vehicle whose stock loadout is in a file, which is encrypted.</summary>
    public Guid ShipWithFileLoadout(string shipClass, string name, Guid maker) =>
        Vehicle(shipClass, name, maker, 1, "Vehicle_Spaceship", new Ptr(_file, _db.Instance(_file, "Scripts/Loadouts/x.xml")));

    /// <summary>A vehicle whose vehicle parameters, of a struct a patch changed, have its name but no crew.</summary>
    public Guid ShipWithoutCrew(string shipClass, string name)
    {
        Text($"vehicle_Name{shipClass}", name);
        var changed = _db.Struct("VehicleComponentParams", -1, new Field("vehicleName", LocaleType));
        return Entity(shipClass, Attach("NOITEM_Vehicle", "Vehicle_Spaceship"), new Ptr(changed, _db.Instance(changed, $"@vehicle_Name{shipClass}")));
    }

    /// <summary>The English text's lines that name the records, each ending in CR LF.</summary>
    public string TextLines => _text.ToString();

    public (DataForgeDatabase Records, GlobalIni Names) Build() =>
        (DataForgeDatabase.Read(_db.Write()), GlobalIni.Parse(Encoding.UTF8.GetBytes(_text.ToString())));

    private Guid Vehicle(string shipClass, string? name, Guid maker, int crew, string subType, Ptr loadout)
    {
        if (name is not null)
        {
            Text($"vehicle_Name{shipClass}", name);
        }

        Text("vehicle_focus_combat", "Combat").Text("vehicle_class_dropship", "<= PLACEHOLDER =>");
        var vehicle = new Ptr(_vehicle, _db.Instance(_vehicle, new Ref(maker), crew, $"@vehicle_Name{shipClass}", "@vehicle_focus_combat", "@vehicle_class_dropship", $"@vehicle_Desc{shipClass}"));
        return Entity(shipClass, Attach("NOITEM_Vehicle", subType), vehicle, DefaultLoadout(loadout));
    }

    private Ptr Attach(string type, string subType = "UNDEFINED") =>
        new(_attach, _db.Instance(_attach, new object?[] { new object?[] { type, subType, 1, 1, new Ref(Guid.Empty), new object?[] { "", "" } } }));

    private Ptr Resources(Ptr capacity, Guid[] resources) =>
        new(_resources, _db.Instance(_resources, capacity, resources.Select(r => (object?)new Ref(r)).ToArray()));

    private Ptr DefaultLoadout(Ptr loadout) => new(_defaultLoadout, _db.Instance(_defaultLoadout, loadout));

    /// <summary>A manual loadout: each entry's nested loadout first, so that this one's entries are a run of their own.</summary>
    private Ptr Manual(Entry[] entries)
    {
        var values = entries
            .Select(e => new object?[] { "hardpoint", e.ClassName, new Ref(e.Reference ?? Guid.Empty), e.Nested is null ? None : Manual(e.Nested) })
            .ToList();
        var first = -1;
        foreach (var value in values)
        {
            var index = _db.Instance(_entry, value);
            first = first < 0 ? index : first;
        }

        return new Ptr(_manual, _db.Instance(_manual, new Run(Math.Max(first, 0), values.Count)));
    }

    /// <summary>An entity's record, <c>EntityClassDefinition.&lt;entityClass&gt;</c>, with <paramref name="components"/>.</summary>
    public Guid Entity(string entityClass, params Ptr[] components) =>
        _db.Record($"EntityClassDefinition.{entityClass}", _entity, _db.Instance(_entity, new object?[] { components.Select(c => (object?)c).ToArray() }));
}
