using System.Globalization;
using System.Text.RegularExpressions;
using Mags.GameData.DataForge;
using static Mags.GameData.Extraction.ItemReader;

namespace Mags.GameData.Extraction;

/// <summary>
/// The released contracts, the factions, their standings and the areas contracts are offered in, from the DataForge
/// database and <c>global.ini</c> (docs/game-data.md "Contracts, Factions and Reputation", docs/universe-store.md
/// "Contracts, Factions and Standings"). A record a patch changed so that a field the extraction reads is gone or of
/// another type is left out and counted, and so is a reference to a record the database lacks and a place the places'
/// table lacks.
/// </summary>
internal sealed partial class ContractsExtraction
{
    // The fields of a generator's handler that hold its contracts. A legacy handler's are in legacyContracts, of
    // another struct, read through their broker entries (Legacy).
    private static readonly string[] ContractLists = ["contracts", "introContracts", "serviceBeaconContracts", "PVPBountyContract"];

    // The ends of a faction's name key that its description key shares the rest of.
    private static readonly string[] NameKeyEnds = ["_RepUI_Name", "_RepUI_DisplayName"];

    private readonly RecordWalk _walk;
    private readonly GlobalIni _names;
    private readonly IReadOnlySet<string> _places;
    private readonly HashSet<Guid> _placeholderLadders = [];

    // Each kept ladder's last standing in its own order, for a legacy contract offered "at least" a standing.
    private readonly Dictionary<Guid, string> _lastStandings = [];

    private ContractsExtraction(DataForgeDatabase records, GlobalIni names, IReadOnlySet<string> places)
    {
        _walk = new RecordWalk(records);
        _names = names;
        _places = places;
    }

    /// <summary>
    /// The contracts, factions and standings of <paramref name="records"/>, named from <paramref name="names"/>, with the
    /// areas' places among <paramref name="places"/>, the places' keys (<c>places.record</c>).
    /// </summary>
    internal static ContractsResult Build(DataForgeDatabase records, GlobalIni names, IReadOnlySet<string> places)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(places);
        var extraction = new ContractsExtraction(records, names, places);
        var walk = extraction._walk;
        var factions = new List<ExtractedFaction>();
        // Only the first faction of a name keeps its text, so that contracts_now, which joins a faction's text by its
        // name, gives each contract held one row.
        var described = new HashSet<string>(StringComparer.Ordinal);
        walk.Each("FactionReputation", record =>
        {
            var displayName = record.Instance.GetString("displayName");
            var name = names.ResolveName(displayName);
            var description = name is not null && !described.Contains(name) && DescriptionKey(displayName) is { } key ? VerseText.Kept(names.ResolveName(key)) : null;
            if (description is not null)
            {
                described.Add(name!);
            }

            factions.Add(new(ClassOf(record), name, description));
        });
        var ladders = new List<ExtractedLadder>();
        var standings = new List<ExtractedStanding>();
        walk.Each("SReputationScopeParams", record =>
        {
            if (extraction.Ladder(record) is { } ladder)
            {
                ladders.Add(ladder.Ladder);
                standings.AddRange(ladder.Standings);
                if (ladder.Standings.Count > 0)
                {
                    extraction._lastStandings[record.Id] = ladder.Standings[^1].Standing;
                }
            }
            else
            {
                extraction._placeholderLadders.Add(record.Id);
            }
        });
        var areas = new List<ExtractedArea>();
        var all = new Found();
        walk.Each("MissionLocality", record =>
        {
            var found = new Found();
            areas.AddRange(extraction.Locality(record, found));
            all.Add(found);
        });
        var contracts = new List<ExtractedContract>();
        walk.Each("ContractGenerator", record =>
        {
            var found = new Found();
            var kept = new List<ExtractedContract>();
            extraction.Generator(record, kept, found);
            contracts.AddRange(kept);
            all.Add(found);
        });
        areas.AddRange(all.Locations.Order(StringComparer.Ordinal).Select(place => new ExtractedArea(place, place)));
        return new ContractsResult(factions, ladders, standings, contracts, areas, walk.Missing, walk.Unreadable, all.Unknown.Count);
    }

    /// <summary>
    /// A faction's description key, from its name's (docs/game-data.md "A Faction's Lore"): <c>@Covalex_RepUI_Name</c>
    /// gives <c>@Covalex_RepUI_Description</c>. Null for a name key of another form, which no record field joins to its text.
    /// </summary>
    internal static string? DescriptionKey(string nameKey)
    {
        if (!nameKey.StartsWith('@'))
        {
            return null;
        }

        foreach (var end in NameKeyEnds)
        {
            if (nameKey.EndsWith(end, StringComparison.OrdinalIgnoreCase) && nameKey.Length > end.Length + 1)
            {
                return nameKey[..^end.Length] + "_RepUI_Description";
            }
        }

        return null;
    }

    /// <summary>
    /// A standing scope and its standings, in its own order; null for a placeholder's, whose every standing is named only
    /// by a placeholder, whose references are not counted, since it is left out whole.
    /// </summary>
    private (ExtractedLadder Ladder, List<ExtractedStanding> Standings)? Ladder(DataForgeRecord record)
    {
        var map = record.Instance.GetClass("standingMap");
        var named = map.GetReferences("standings").OfType<DataForgeRecord>().ToList();
        if (named.Count > 0 && named.TrueForAll(s => _names.IsPlaceholder(s.Instance.GetString("displayName"))))
        {
            return null;
        }

        var ladder = ClassOf(record);
        var standings = _walk.AllReferenced(map, "standings")
            .Select(s => new ExtractedStanding(ladder, ClassOf(s), _names.ResolveName(s.Instance.GetString("displayName")), s.Instance.GetInt64("minReputation")))
            .ToList();
        return (new ExtractedLadder(ladder, _names.ResolveName(record.Instance.GetString("displayName"))), standings);
    }

    /// <summary>A <c>MissionLocality</c>'s places, each once, and each the places' table lacks left out and counted.</summary>
    private List<ExtractedArea> Locality(DataForgeRecord record, Found found)
    {
        var areas = new List<ExtractedArea>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var place in _walk.AllReferenced(record.Instance, "availableLocations"))
        {
            if (Known(place.Name, found) && seen.Add(place.Name))
            {
                areas.Add(new ExtractedArea(record.Name, place.Name));
            }
        }

        return areas;
    }

    /// <summary>
    /// Adds the released contracts of a generator's released handlers to <paramref name="contracts"/>, and to
    /// <paramref name="found"/> the places they name as an area alone and those the places' table lacks: only a handler's
    /// that keeps a contract, so that a place no released contract names is neither an area nor counted.
    /// </summary>
    private void Generator(DataForgeRecord record, List<ExtractedContract> contracts, Found found)
    {
        foreach (var handler in record.Instance.GetPointers("generators"))
        {
            if (handler is null || handler.GetBoolean("notForRelease"))
            {
                continue;
            }

            var owner = OwnerOf(handler);
            var handlerFound = new Found();
            var handlerAreas = Areas(handler.GetClass("defaultAvailability").GetPointers("prerequisites"), handlerFound);
            var kept = 0;
            foreach (var list in ContractLists.Where(handler.HasField))
            {
                foreach (var contract in handler.GetClasses(list))
                {
                    if (!contract.GetBoolean("notForRelease"))
                    {
                        contracts.Add(Contract(contract, owner, handlerAreas, handlerFound));
                        kept++;
                    }
                }
            }

            // A legacy contract takes its areas from its entry alone, never the handler's.
            if (handler.HasField("legacyContracts"))
            {
                foreach (var legacy in handler.GetClasses("legacyContracts"))
                {
                    if (Legacy(legacy, found) is { } contract)
                    {
                        contracts.Add(contract);
                    }
                }
            }

            if (kept > 0)
            {
                found.Add(handlerFound);
            }
        }
    }

    /// <summary>
    /// A handler's faction and ladder, or a legacy contract's requirement's, each null where it names none or one the
    /// database lacks, the ladder also where it is a placeholder's, which the ladders leave out; and whether it named a
    /// faction, found or not.
    /// </summary>
    private Owner OwnerOf(DataForgeInstance handler)
    {
        var namesFaction = handler.HasField("factionReputation") && handler.GetReferenceId("factionReputation") != Guid.Empty;
        var faction = namesFaction ? _walk.Referenced(handler, "factionReputation") : null;
        var ladder = handler.HasField("reputationScope") ? _walk.Referenced(handler, "reputationScope") : null;
        return new Owner(faction, ladder is not null && _placeholderLadders.Contains(ladder.Id) ? null : ladder, namesFaction);
    }

    /// <summary>
    /// A legacy contract, read through its <c>MissionBrokerEntry</c> (docs/universe-store.md "The legacy contracts");
    /// null where it or its entry is not for release, and where it names no entry the database holds or one it can't
    /// read, each counted. Only a contract kept adds its places to <paramref name="found"/>.
    /// </summary>
    private ExtractedContract? Legacy(DataForgeInstance legacy, Found found)
    {
        ExtractedContract? contract = null;
        var entryFound = new Found();
        _walk.TryRead(() =>
        {
            if (!legacy.GetBoolean("notForRelease")
                && _walk.Referenced(legacy, "missionBrokerEntry", required: true) is { } entry
                && !entry.Instance.GetBoolean("notForRelease"))
            {
                contract = FromEntry(legacy, entry.Instance, entryFound);
            }
        });
        if (contract is not null)
        {
            found.Add(entryFound);
        }

        return contract;
    }

    /// <summary>A released legacy contract's row from its own ID and name and its entry's faction, standings, reputation, areas, title and kind.</summary>
    private ExtractedContract FromEntry(DataForgeInstance legacy, DataForgeInstance entry, Found found)
    {
        var requirement = Requirement(entry);

        // With no requirement read, its faction is not known, so that no faction's amount is taken for its own.
        var owner = requirement is null ? new Owner(null, null, NamesFaction: true) : OwnerOf(requirement);
        var (min, max) = requirement is null ? (null, null) : Standings(requirement);
        var areas = new List<string>();
        if (_walk.Referenced(entry, "localityAvailable") is { } locality)
        {
            areas.Add(locality.Name);
        }

        if (_walk.Referenced(entry, "locationMissionAvailable") is { } place && Known(place.Name, found))
        {
            areas.Add(place.Name);
            found.Locations.Add(place.Name);
        }

        // Which of the five lists is which outcome is not stated, so only the first that holds an amount is read.
        var amounts = entry.GetClasses("missionResultReputationRewards")
            .Select(list => list.GetClasses("reputationAmounts"))
            .FirstOrDefault(list => list.Count > 0) ?? [];
        var gives = Gives([.. amounts.Select(a => (a.GetReferenceId("factionReputation"), a.GetReferenceId("reputationScope"), a))], calculated: false, owner);
        return new ExtractedContract(
            legacy.GetGuid("id").ToString("D", CultureInfo.InvariantCulture),
            legacy.GetString("debugName"),
            Title(entry.GetString("title")),
            _walk.Referenced(entry, "type") is { } type ? ClassOf(type) : null,
            owner.Faction is null ? null : ClassOf(owner.Faction),
            owner.Ladder is null ? null : ClassOf(owner.Ladder),
            min,
            max,
            gives,
            areas,
            []);
    }

    /// <summary>
    /// The one requirement of a broker entry's reputation requirements, which names its faction, ladder and standing;
    /// null, and the entry counted as one it can't read, where it holds more or fewer, or one of another kind.
    /// </summary>
    private DataForgeInstance? Requirement(DataForgeInstance entry)
    {
        var expression = entry.GetPointer("reputationRequirements")?.GetPointers("expression") ?? [];
        if (expression is [{ StructName: "SReputationMissionGiverRequirementParams" } requirement])
        {
            return requirement;
        }

        _walk.CountUnreadable();
        return null;
    }

    /// <summary>
    /// The standings a legacy contract is offered at, from its requirement: "at least" a standing as that standing
    /// through the last of its ladder, "equal to" as the standing alone; both null for a standing or ladder the database
    /// lacks, for a placeholder's ladder, whose standings <c>standings</c> leaves out, and for another comparison, which
    /// counts the entry as one it can't read.
    /// </summary>
    private (string? Min, string? Max) Standings(DataForgeInstance requirement)
    {
        var comparison = requirement.GetString("comparison");
        if (comparison is not ("GreaterThanOrEqualTo" or "EqualTo"))
        {
            _walk.CountUnreadable();
            return (null, null);
        }

        if (_walk.Referenced(requirement, "standing", required: true) is not { } record
            || _placeholderLadders.Contains(requirement.GetReferenceId("reputationScope")))
        {
            return (null, null);
        }

        var standing = ClassOf(record);
        if (comparison == "EqualTo")
        {
            return (standing, standing);
        }

        return _lastStandings.TryGetValue(requirement.GetReferenceId("reputationScope"), out var last) ? (standing, last) : (null, null);
    }

    /// <summary>A released contract, with its handler's faction, ladder and areas.</summary>
    private ExtractedContract Contract(DataForgeInstance contract, Owner owner, List<string> handlerAreas, Found found)
    {
        var areas = new List<string>(handlerAreas);
        if (contract.HasField("additionalPrerequisites"))
        {
            areas.AddRange(Areas(contract.GetPointers("additionalPrerequisites"), found));
        }

        var title = contract.GetClass("paramOverrides").GetClasses("stringParamOverrides")
            .FirstOrDefault(p => p.GetString("param") == "Title") is { } param
            ? Title(param.GetString("value"))
            : null;
        var (gives, pools) = Results(contract.GetClass("contractResults").GetPointers("contractResults"), owner);
        return new ExtractedContract(
            contract.GetGuid("id").ToString("D", CultureInfo.InvariantCulture),
            contract.GetString("debugName"),
            title,
            _walk.Referenced(contract, "template") is { } template ? ClassOf(template) : null,
            owner.Faction is null ? null : ClassOf(owner.Faction),
            owner.Ladder is null ? null : ClassOf(owner.Ladder),
            Standing(contract, "minStanding"),
            Standing(contract, "maxStanding"),
            gives,
            [.. areas.Distinct(StringComparer.Ordinal)],
            pools);
    }

    /// <summary>A career contract's standing; null for a contract of another kind, or with no range.</summary>
    private string? Standing(DataForgeInstance contract, string field) =>
        contract.HasField(field) && _walk.Referenced(contract, field) is { } standing ? ClassOf(standing) : null;

    /// <summary>
    /// The reputation a contract's results give its own faction on its own ladder, and the blueprint pools they give,
    /// each once. The fixed amount is the result's of its faction and ladder, else of its faction, else, for a contract
    /// whose handler names no faction, its first; 0 where it has none, and null where a calculated amount stands for it,
    /// or the amount's record or the handler's faction's is missing, so that a faction's amount is never another's.
    /// </summary>
    private (long? Gives, List<ExtractedContractPool> Pools) Results(IReadOnlyList<DataForgeInstance?> results, Owner owner)
    {
        var fixedAmounts = new List<(Guid Faction, Guid Ladder, DataForgeInstance Amounts)>();
        var calculated = false;
        var pools = new List<ExtractedContractPool>();
        foreach (var result in results)
        {
            switch (result?.StructName)
            {
                case "ContractResult_LegacyReputation":
                    var amounts = result.GetClass("contractResultReputationAmounts");
                    fixedAmounts.Add((amounts.GetReferenceId("factionReputation"), amounts.GetReferenceId("reputationScope"), amounts));
                    break;
                case "ContractResult_CalculatedReputation":
                    calculated = true;
                    break;
                case "BlueprintRewards":
                    if (_walk.Referenced(result, "blueprintPool", required: true) is { } pool && pools.TrueForAll(p => p.Pool != ClassOf(pool)))
                    {
                        pools.Add(new ExtractedContractPool(ClassOf(pool), Decimal(result.GetSingle("chance"))));
                    }

                    break;
                default:
                    break;
            }
        }

        return (Gives(fixedAmounts, calculated, owner), pools);
    }

    /// <summary>
    /// The fixed reputation of <paramref name="fixedAmounts"/>, each an <c>SReputationAmountParams</c> with its faction
    /// and ladder, for <paramref name="owner"/>'s faction on its ladder, else for its faction, else, where it names no
    /// faction, the first; 0 where none is, and null where <paramref name="calculated"/> stands for it, or the amount's
    /// record or the owner's faction's is missing.
    /// </summary>
    private long? Gives(List<(Guid Faction, Guid Ladder, DataForgeInstance Amounts)> fixedAmounts, bool calculated, Owner owner)
    {
        if (owner.NamesFaction && owner.Faction is null)
        {
            return fixedAmounts.Count == 0 && !calculated ? 0 : null;
        }

        var faction = owner.Faction;
        var own = faction is null
            ? fixedAmounts.FirstOrDefault()
            : fixedAmounts.Find(a => a.Faction == faction.Id && a.Ladder == owner.Ladder?.Id) is { Amounts: not null } exact
                ? exact
                : fixedAmounts.Find(a => a.Faction == faction.Id);
        if (own.Amounts is null)
        {
            return calculated ? null : 0;
        }

        return _walk.Referenced(own.Amounts, "reward", required: true) is { } reward ? reward.Instance.GetInt32("reputationAmount") : null;
    }

    /// <summary>
    /// The areas a contract's prerequisites name: a locality's record, and a place's own, which is added to
    /// <paramref name="found"/>'s locations. A place the places' table lacks is left out and added to its unknown.
    /// </summary>
    private List<string> Areas(IReadOnlyList<DataForgeInstance?> prerequisites, Found found)
    {
        var areas = new List<string>();
        foreach (var prerequisite in prerequisites)
        {
            switch (prerequisite?.StructName)
            {
                case "ContractPrerequisite_Locality":
                    if (_walk.Referenced(prerequisite, "localityAvailable", required: true) is { } locality)
                    {
                        areas.Add(locality.Name);
                    }

                    break;
                case "ContractPrerequisite_Location":
                    if (_walk.Referenced(prerequisite, "locationAvailable", required: true) is { } place && Known(place.Name, found))
                    {
                        areas.Add(place.Name);
                        found.Locations.Add(place.Name);
                    }

                    break;
                default:
                    break;
            }
        }

        return areas;
    }

    /// <summary>Whether the places' table holds <paramref name="place"/>; one it lacks is added to <paramref name="found"/>'s unknown.</summary>
    private bool Known(string place, Found found)
    {
        if (_places.Contains(place))
        {
            return true;
        }

        found.Unknown.Add(place);
        return false;
    }

    /// <summary>A title's text without its <c>~mission(…)</c> tokens; null where nothing is left.</summary>
    private string? Title(string locale)
    {
        if (_names.ResolveName(locale) is not { } text)
        {
            return null;
        }

        var title = Spaces().Replace(MissionToken().Replace(text, " "), " ").Trim(' ', ':', ',', '-', '–');
        return title.Length == 0 ? null : title;
    }

    // A token the game fills in as it offers a contract, such as ~mission(Location).
    [GeneratedRegex(@"~mission\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex MissionToken();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    /// <summary>A handler's faction and ladder, and whether it named a faction, found or not.</summary>
    private sealed record Owner(DataForgeRecord? Faction, DataForgeRecord? Ladder, bool NamesFaction);

    /// <summary>
    /// What a record's read finds beside its rows: the places named as an area alone, and the places the places' table
    /// lacks, kept apart until the record is read whole, so that a record it can't read counts none (<see cref="RecordWalk.Each"/>).
    /// </summary>
    private sealed class Found
    {
        public HashSet<string> Locations { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Unknown { get; } = new(StringComparer.Ordinal);

        public void Add(Found other)
        {
            Locations.UnionWith(other.Locations);
            Unknown.UnionWith(other.Unknown);
        }
    }
}
