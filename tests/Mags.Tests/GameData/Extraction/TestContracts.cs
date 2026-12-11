using Mags.GameData.DataForge;
using Mags.GameData.Extraction;
using Mags.Tests.GameData.DataForge;
using static Mags.Tests.GameData.DataForge.TestDataForge;

namespace Mags.Tests.GameData.Extraction;

/// <summary>
/// A made-up DataForge database of contract generators, factions, standing scopes, localities and the places they name,
/// laid out as the game's are (docs/universe-store.md "Contracts, Factions and Standings"), beside <see cref="TestShips"/>'
/// records, with no bytes from the game (DEV-7).
/// </summary>
internal sealed class TestContracts
{
    private readonly TestDataForge _db;
    private readonly int _faction;
    private readonly int _standing;
    private readonly int _scope;
    private int _place = -1;
    private readonly int _locality;
    private readonly int _template;
    private readonly int _amount;
    private readonly int _inLocality;
    private readonly int _atLocation;
    private readonly int _crimeStat;
    private readonly int _stringParam;
    private readonly int _legacy;
    private readonly int _calculated;
    private readonly int _blueprints;
    private readonly int _contract;
    private readonly int _career;
    private readonly int _careerHandler;
    private readonly int _listHandler;
    private readonly int _generator;
    private readonly int _amounts;
    private readonly int _amountList;
    private readonly int _requirement;
    private readonly int _requirements;
    private readonly int _entry;
    private readonly int _contractLegacy;
    private readonly int _legacyHandler;
    private int _missionType = -1;
    private int _changedEntry = -1;

    public TestContracts()
        : this(new TestDataForge())
    {
    }

    /// <param name="db">The database to add the records to, such as a made-up channel's.</param>
    /// <param name="ships">The ships' records over the same database, whose English text this adds to; new ones when null.</param>
    public TestContracts(TestDataForge db, TestShips? ships = null)
    {
        _db = db;
        Ships = ships ?? new TestShips(db);
        _faction = _db.Struct("FactionReputation", -1, new Field("displayName", LocaleType));
        _standing = _db.Struct("SReputationStandingParams", -1, new Field("displayName", LocaleType), new Field("minReputation", Int64Type));
        var map = _db.Struct("SReputationStandingMapParams", -1, new Field("reputationCeiling", Int64Type), new Field("standings", ReferenceType, IsArray: true));
        _scope = _db.Struct("SReputationScopeParams", -1, new Field("displayName", LocaleType), new Field("standingMap", ClassType, Struct: map));
        _locality = _db.Struct("MissionLocality", -1, new Field("availableLocations", ReferenceType, IsArray: true));
        _template = _db.Struct("ContractTemplate", -1, new Field("notForRelease", BooleanType));
        _amount = _db.Struct("SReputationRewardAmount", -1, new Field("reputationAmount", Int32Type));
        _inLocality = _db.Struct("ContractPrerequisite_Locality", -1, new Field("localityAvailable", ReferenceType));
        _atLocation = _db.Struct("ContractPrerequisite_Location", -1, new Field("locationAvailable", ReferenceType));
        _crimeStat = _db.Struct("ContractPrerequisite_CrimeStat", -1, new Field("minCrimeStat", SingleType), new Field("maxCrimeStat", SingleType));
        var availability = _db.Struct("ContractAvailability", -1, new Field("prerequisites", StrongPointerType, IsArray: true));
        _stringParam = _db.Struct("ContractStringParam", -1, new Field("param", EnumChoiceType), new Field("value", LocaleType));
        var overrides = _db.Struct("ContractParamOverrides", -1, new Field("stringParamOverrides", ClassType, IsArray: true, Struct: _stringParam));
        _amounts = _db.Struct("SReputationAmountParams", -1, new Field("factionReputation", ReferenceType), new Field("reputationScope", ReferenceType), new Field("reward", ReferenceType));
        _legacy = _db.Struct("ContractResult_LegacyReputation", -1, new Field("contractResultReputationAmounts", ClassType, Struct: _amounts));
        _calculated = _db.Struct("ContractResult_CalculatedReputation", -1, new Field("factionReputation", ReferenceType));
        _blueprints = _db.Struct("BlueprintRewards", -1, new Field("chance", SingleType), new Field("blueprintPool", ReferenceType));
        var results = _db.Struct("ContractResults", -1, new Field("contractResults", StrongPointerType, IsArray: true));
        Field[] contractFields =
        [
            new("id", GuidType), new("notForRelease", BooleanType), new("debugName", StringType), new("template", ReferenceType),
            new("paramOverrides", ClassType, Struct: overrides), new("additionalPrerequisites", StrongPointerType, IsArray: true),
            new("contractResults", ClassType, Struct: results),
        ];
        _contract = _db.Struct("Contract", -1, contractFields);
        _career = _db.Struct("CareerContract", -1, [.. contractFields, new("minStanding", ReferenceType), new("maxStanding", ReferenceType)]);
        _careerHandler = _db.Struct(
            "ContractGeneratorHandler_Career",
            -1,
            new Field("notForRelease", BooleanType),
            new Field("defaultAvailability", ClassType, Struct: availability),
            new Field("introContracts", ClassType, IsArray: true, Struct: _contract),
            new Field("factionReputation", ReferenceType),
            new Field("reputationScope", ReferenceType),
            new Field("contracts", ClassType, IsArray: true, Struct: _career));
        _listHandler = _db.Struct(
            "ContractGeneratorHandler_List",
            -1,
            new Field("notForRelease", BooleanType),
            new Field("defaultAvailability", ClassType, Struct: availability),
            new Field("contracts", ClassType, IsArray: true, Struct: _contract));
        _generator = _db.Struct("ContractGenerator", -1, new Field("generators", StrongPointerType, IsArray: true));
        _amountList = _db.Struct("SReputationAmountListParams", -1, new Field("reputationAmounts", ClassType, IsArray: true, Struct: _amounts));
        _requirement = _db.Struct(
            "SReputationMissionGiverRequirementParams",
            -1,
            new Field("factionReputation", ReferenceType),
            new Field("reputationScope", ReferenceType),
            new Field("comparison", EnumChoiceType),
            new Field("standing", ReferenceType));
        _requirements = _db.Struct("SReputationMissionRequirementsParams", -1, new Field("expression", StrongPointerType, IsArray: true));
        _entry = _db.Struct(
            "MissionBrokerEntry",
            -1,
            new Field("notForRelease", BooleanType),
            new Field("title", LocaleType),
            new Field("type", ReferenceType),
            new Field("localityAvailable", ReferenceType),
            new Field("locationMissionAvailable", ReferenceType),
            new Field("missionResultReputationRewards", ClassType, IsArray: true, Struct: _amountList),
            new Field("reputationRequirements", StrongPointerType));
        _contractLegacy = _db.Struct(
            "ContractLegacy",
            -1,
            new Field("id", GuidType),
            new Field("notForRelease", BooleanType),
            new Field("debugName", StringType),
            new Field("missionBrokerEntry", ReferenceType));
        _legacyHandler = _db.Struct(
            "ContractGeneratorHandler_Legacy",
            -1,
            new Field("notForRelease", BooleanType),
            new Field("defaultAvailability", ClassType, Struct: availability),
            new Field("legacyContracts", ClassType, IsArray: true, Struct: _contractLegacy));
    }

    /// <summary>
    /// A legacy contract and its broker entry: whether each is released, the entry's title, kind, the requirement's
    /// faction, ladder, comparison and standing, held <paramref name="Requirements"/> times, where it is offered, and its
    /// reward lists, each a list of a faction's amount on a ladder. <paramref name="Entry"/> names another record in
    /// place of a new entry, such as none or one the database lacks; <paramref name="Changed"/> gives it an entry of a
    /// struct a patch changed.
    /// </summary>
    public sealed record LegacySpec(
        string Name,
        string? Title = null,
        Guid? Kind = null,
        bool Released = true,
        bool EntryReleased = true,
        Guid? Faction = null,
        Guid? Ladder = null,
        string Comparison = "GreaterThanOrEqualTo",
        Guid? Standing = null,
        int Requirements = 1,
        Guid? Locality = null,
        Guid? Place = null,
        (Guid Faction, Guid Ladder, int Amount)[][]? Rewards = null,
        Guid? Entry = null,
        bool Changed = false)
    {
        public Guid Id { get; init; } = Guid.NewGuid();
    }

    /// <summary>A contract to add to a handler: its definition, title and template, whether it is released, where it is offered, what it gives, and its standings.</summary>
    public sealed record Spec(string Name, string? Title = null, Guid? Template = null, bool Released = true, Ptr[]? Prerequisites = null, Ptr[]? Results = null, Guid? Min = null, Guid? Max = null)
    {
        public Guid Id { get; init; } = Guid.NewGuid();
    }

    /// <summary>The ships, items and blueprints in the same database, and the English text.</summary>
    public TestShips Ships { get; }

    /// <summary>A faction, named by <c>@faction_&lt;record&gt;</c> when <paramref name="name"/> is given.</summary>
    public Guid Faction(string record, string? name) =>
        _db.Record($"FactionReputation.{record}", _faction, _db.Instance(_faction, Named("faction", record, name)));

    /// <summary>
    /// A faction named as the game names one with lore, by <c>@&lt;prefix&gt;&lt;nameEnd&gt;</c>, with its description
    /// by <c>@&lt;prefix&gt;_RepUI_Description</c> when <paramref name="description"/> is given.
    /// </summary>
    public Guid LoreFaction(string record, string prefix, string name, string? description, string nameEnd = "_RepUI_Name")
    {
        Ships.Text(prefix + nameEnd, name);
        if (description is not null)
        {
            Ships.Text($"{prefix}_RepUI_Description", description);
        }

        return _db.Record($"FactionReputation.{record}", _faction, _db.Instance(_faction, $"@{prefix}{nameEnd}"));
    }

    /// <summary>A standing that needs <paramref name="least"/> reputation.</summary>
    public Guid Standing(string record, string? name, long least) =>
        _db.Record($"SReputationStandingParams.{record}", _standing, _db.Instance(_standing, Named("standing", record, name), least));

    /// <summary>A standing scope holding <paramref name="standings"/>, in that order.</summary>
    public Guid Ladder(string record, string? name, params Guid[] standings) =>
        _db.Record($"SReputationScopeParams.{record}", _scope, _db.Instance(
            _scope,
            Named("scope", record, name),
            new object?[] { 100000L, standings.Select(s => (object?)new Ref(s)).ToArray() }));

    /// <summary>A starmap record, <c>StarMapObject.&lt;record&gt;</c>.</summary>
    public Guid Place(string record)
    {
        _place = _place < 0 ? _db.Struct("StarMapObject", -1, new Field("name", LocaleType)) : _place;
        return _db.Record($"StarMapObject.{record}", _place, _db.Instance(_place, "@LOC_PLACEHOLDER"));
    }

    /// <summary>A locality holding <paramref name="places"/>.</summary>
    public Guid Locality(string record, params Guid[] places) =>
        _db.Record($"MissionLocality.{record}", _locality, _db.Instance(_locality, new object?[] { places.Select(p => (object?)new Ref(p)).ToArray() }));

    public Guid Template(string record) => _db.Record($"ContractTemplate.{record}", _template, _db.Instance(_template, false));

    public Ptr InLocality(Guid locality) => new(_inLocality, _db.Instance(_inLocality, new Ref(locality)));

    public Ptr AtLocation(Guid place) => new(_atLocation, _db.Instance(_atLocation, new Ref(place)));

    public Ptr CrimeStat() => new(_crimeStat, _db.Instance(_crimeStat, 0f, 2f));

    /// <summary>A fixed reputation of <paramref name="amount"/> for <paramref name="faction"/> on <paramref name="ladder"/>.</summary>
    public Ptr Reputation(Guid faction, Guid ladder, int amount) =>
        Reputation(faction, ladder, _db.Record($"SReputationRewardAmount.Amount_{amount}_{Guid.NewGuid():N}", _amount, _db.Instance(_amount, amount)));

    /// <summary>A fixed reputation whose amount is the record <paramref name="reward"/>, which may be none the database holds.</summary>
    public Ptr Reputation(Guid faction, Guid ladder, Guid reward) =>
        new(_legacy, _db.Instance(_legacy, new object?[] { new object?[] { new Ref(faction), new Ref(ladder), new Ref(reward) } }));

    public Ptr Calculated(Guid faction) => new(_calculated, _db.Instance(_calculated, new Ref(faction)));

    public Ptr Pool(Guid pool, float chance) => new(_blueprints, _db.Instance(_blueprints, chance, new Ref(pool)));

    /// <summary>A generator with a career handler of <paramref name="faction"/> on <paramref name="ladder"/>, offered in <paramref name="areas"/>.</summary>
    public void Career(string generator, Guid faction, Guid ladder, Ptr[] areas, Spec[] contracts, Spec[]? intro = null, bool released = true)
    {
        var introRun = Contracts(_contract, intro ?? [], career: false);
        var run = Contracts(_career, contracts, career: true);
        var handler = new Ptr(_careerHandler, _db.Instance(
            _careerHandler,
            !released,
            new object?[] { areas.Select(a => (object?)a).ToArray() },
            introRun,
            new Ref(faction),
            new Ref(ladder),
            run));
        Generator(generator, handler);
    }

    /// <summary>A generator with a list handler, which names no faction, offered in <paramref name="areas"/>.</summary>
    public void List(string generator, Ptr[] areas, params Spec[] contracts)
    {
        var run = Contracts(_contract, contracts, career: false);
        Generator(generator, new Ptr(_listHandler, _db.Instance(_listHandler, false, new object?[] { areas.Select(a => (object?)a).ToArray() }, run)));
    }

    /// <summary>A generator whose handler is of a struct a patch changed, which lacks its contracts' release flag.</summary>
    public void ChangedGenerator(string generator)
    {
        var changed = _db.Struct("ContractGeneratorHandler_Career", -1, new Field("defaultAvailability", ClassType, Struct: _db.Struct("ContractAvailability", -1)));
        Generator(generator, new Ptr(changed, _db.Instance(changed, new object?[] { Array.Empty<object?>() })));
    }

    /// <summary>A mission type, <c>MissionType.&lt;record&gt;</c>.</summary>
    public Guid MissionType(string record)
    {
        _missionType = _missionType < 0 ? _db.Struct("MissionType", -1) : _missionType;
        return _db.Record($"MissionType.{record}", _missionType, _db.Instance(_missionType));
    }

    /// <summary>A generator with a legacy handler holding <paramref name="contracts"/>, each with its broker entry, offered in <paramref name="areas"/>.</summary>
    public void Legacy(string generator, LegacySpec[] contracts, bool released = true, Ptr[]? areas = null)
    {
        var rows = contracts.Select(spec => new object?[] { spec.Id, !spec.Released, spec.Name, new Ref(spec.Entry ?? Entry(spec)) }).ToList();
        var first = -1;
        foreach (var row in rows)
        {
            var index = _db.Instance(_contractLegacy, row);
            first = first < 0 ? index : first;
        }

        Generator(generator, new Ptr(_legacyHandler, _db.Instance(_legacyHandler, !released, new object?[] { (areas ?? []).Select(a => (object?)a).ToArray() }, new Run(Math.Max(first, 0), rows.Count))));
    }

    public (DataForgeDatabase Records, GlobalIni Names) Build() => Ships.Build();

    /// <summary>A legacy contract's broker entry, <c>MissionBrokerEntry.&lt;name&gt;</c>, as the game names it.</summary>
    private Guid Entry(LegacySpec spec)
    {
        var record = $"MissionBrokerEntry.{spec.Name}";
        if (spec.Changed)
        {
            _changedEntry = _changedEntry < 0 ? _db.Struct("MissionBrokerEntry", -1, new Field("notForRelease", BooleanType)) : _changedEntry;
            return _db.Record(record, _changedEntry, _db.Instance(_changedEntry, false));
        }

        if (spec.Title is not null)
        {
            Ships.Text($"title_{spec.Name}", spec.Title);
        }

        // Each list's amounts are a run of their own, written before the lists that hold them.
        var lists = (spec.Rewards ?? []).Select(list =>
        {
            var amounts = list.Select(a => _db.Instance(
                _amounts,
                new Ref(a.Faction),
                new Ref(a.Ladder),
                new Ref(_db.Record($"SReputationRewardAmount.Amount_{a.Amount}_{Guid.NewGuid():N}", _amount, _db.Instance(_amount, a.Amount))))).ToList();
            return new Run(amounts.Count > 0 ? amounts[0] : 0, amounts.Count);
        }).ToList();
        var firstList = -1;
        foreach (var amounts in lists)
        {
            var index = _db.Instance(_amountList, amounts);
            firstList = firstList < 0 ? index : firstList;
        }

        var requirements = Enumerable.Range(0, spec.Requirements)
            .Select(_ => (object?)new Ptr(_requirement, _db.Instance(
                _requirement,
                new Ref(spec.Faction ?? Guid.Empty),
                new Ref(spec.Ladder ?? Guid.Empty),
                spec.Comparison,
                new Ref(spec.Standing ?? Guid.Empty))))
            .ToArray();
        return _db.Record(record, _entry, _db.Instance(
            _entry,
            !spec.EntryReleased,
            $"@title_{spec.Name}",
            new Ref(spec.Kind ?? Guid.Empty),
            new Ref(spec.Locality ?? Guid.Empty),
            new Ref(spec.Place ?? Guid.Empty),
            new Run(Math.Max(firstList, 0), lists.Count),
            new Ptr(_requirements, _db.Instance(_requirements, new object?[] { requirements }))));
    }

    private void Generator(string name, Ptr handler) =>
        _db.Record($"ContractGenerator.{name}", _generator, _db.Instance(_generator, new object?[] { new object?[] { handler } }));

    /// <summary>The contracts as a run of instances of <paramref name="structIndex"/>, each one's parameters a run of their own first.</summary>
    private Run Contracts(int structIndex, Spec[] specs, bool career)
    {
        var values = specs.Select(spec =>
        {
            var parameters = new List<int>();
            if (spec.Title is not null)
            {
                Ships.Text($"title_{spec.Name}", spec.Title);
                parameters.Add(_db.Instance(_stringParam, "Description", "@desc"));
                parameters.Add(_db.Instance(_stringParam, "Title", $"@title_{spec.Name}"));
            }

            var parameterRun = new Run(parameters.Count > 0 ? parameters[0] : 0, parameters.Count);
            var row = new List<object?>
            {
                spec.Id,
                !spec.Released,
                spec.Name,
                new Ref(spec.Template ?? Guid.Empty),
                new object?[] { parameterRun },
                (spec.Prerequisites ?? []).Select(p => (object?)p).ToArray(),
                new object?[] { (spec.Results ?? []).Select(r => (object?)r).ToArray() },
            };
            if (career)
            {
                row.Add(new Ref(spec.Min ?? Guid.Empty));
                row.Add(new Ref(spec.Max ?? Guid.Empty));
            }

            return row.ToArray();
        }).ToList();
        var first = -1;
        foreach (var value in values)
        {
            var index = _db.Instance(structIndex, value);
            first = first < 0 ? index : first;
        }

        return new Run(Math.Max(first, 0), values.Count);
    }

    private string Named(string prefix, string record, string? name)
    {
        if (name is not null)
        {
            Ships.Text($"{prefix}_{record}", name);
        }

        return $"@{prefix}_{record}";
    }
}
