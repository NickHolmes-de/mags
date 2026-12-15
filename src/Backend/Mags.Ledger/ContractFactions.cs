namespace Mags.Ledger;

/// <summary>
/// The faction of each contract the universe's stores know, by channel (docs/ledger-runs.md "A Contract's Faction"): the display name of its handler's
/// faction, found by the contract's definition ID, or by its definition's name where that stands for one contract. The
/// app reads it from the stores' files, so that the ledger depends on no store.
/// </summary>
public sealed class ContractFactions
{
    private readonly List<(string Channel, Known Contracts)> _stores = [];

    /// <summary>No store: every contract's faction is the issuer's or the giver's.</summary>
    public static ContractFactions None { get; } = new([]);

    /// <param name="stores">
    /// Each store's channel and its contracts, each with its ID, its definition's name and its faction's name (null for a
    /// contract whose handler names none), in the order the report reads the stores, LIVE's first.
    /// </param>
    public ContractFactions(IEnumerable<(string Channel, IEnumerable<StoreContract> Contracts)> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);
        foreach (var (channel, contracts) in stores)
        {
            var known = new Known();
            foreach (var contract in contracts)
            {
                known.ById[contract.Id] = contract.Faction;
                known.ByName[contract.Name] = known.ByName.TryGetValue(contract.Name, out var named) ? named with { Count = named.Count + 1 } : (contract.Faction, 1);
            }

            _stores.Add((channel, known));
        }
    }

    /// <summary>
    /// The faction of a contract: from the store of <paramref name="channel"/> first, then the others in their order, the
    /// first that knows the contract, by <paramref name="definitionId"/>, or without one by <paramref name="definition"/>
    /// where it stands for one contract. Null when no store knows it, or the one that does names no faction.
    /// </summary>
    public string? Of(string? channel, string? definitionId, string? definition)
    {
        if (definitionId is null && definition is null)
        {
            return null;
        }

        foreach (var (_, contracts) in _stores.Where(store => string.Equals(store.Channel, channel, StringComparison.OrdinalIgnoreCase)))
        {
            if (Find(contracts, definitionId, definition, out var faction))
            {
                return faction;
            }
        }

        foreach (var (_, contracts) in _stores.Where(store => !string.Equals(store.Channel, channel, StringComparison.OrdinalIgnoreCase)))
        {
            if (Find(contracts, definitionId, definition, out var faction))
            {
                return faction;
            }
        }

        return null;
    }

    private static bool Find(Known contracts, string? definitionId, string? definition, out string? faction)
    {
        if (definitionId is not null)
        {
            return contracts.ById.TryGetValue(definitionId, out faction);
        }

        // A name that stands for two contracts gives no faction from the store, and no later store is asked.
        if (definition is not null && contracts.ByName.TryGetValue(definition, out var named))
        {
            faction = named.Count == 1 ? named.Faction : null;
            return true;
        }

        faction = null;
        return false;
    }

    private sealed class Known
    {
        public Dictionary<string, string?> ById { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, (string? Faction, int Count)> ByName { get; } = new(StringComparer.Ordinal);
    }
}

/// <summary>A contract a universe's store knows: its ID, its definition's name and its faction's name, null for none.</summary>
public readonly record struct StoreContract(string Id, string Name, string? Faction);
