using Mags.GameData.Extraction;
using Mags.Store.Queries;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// Maps the extraction's contracts, factions and standings to the <c>universe</c> tables <c>factions</c>,
/// <c>ladders</c>, <c>standings</c>, <c>contracts</c>, <c>areas</c>, <c>contract_areas</c> and <c>contract_pools</c>
/// (docs/universe-store.md "Contracts, Factions and Standings"), which the extraction's command writes into the
/// universe's file (<see cref="UniverseFile"/>). The app reads them only by copying the file's tables, so no mapping
/// back is needed.
/// </summary>
internal static class ContractsAdapter
{
    /// <summary>Adds the rows of <paramref name="contracts"/> to <paramref name="rows"/>, the <c>universe</c> schema's.</summary>
    public static void Add(StoreRows rows, ContractsResult contracts)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(contracts);
        foreach (var faction in contracts.Factions)
        {
            rows.Add(StoreTables.Factions, faction.Faction, faction.Name, faction.Description);
        }

        foreach (var ladder in contracts.Ladders)
        {
            rows.Add(StoreTables.Ladders, ladder.Ladder, ladder.Name);
        }

        foreach (var standing in contracts.Standings)
        {
            rows.Add(StoreTables.Standings, standing.Ladder, standing.Standing, standing.Name, standing.MinReputation);
        }

        foreach (var contract in contracts.Contracts)
        {
            rows.Add(StoreTables.Contracts,
                contract.Id,
                contract.Name,
                contract.Title,
                contract.Kind,
                contract.Faction,
                contract.Ladder,
                contract.MinStanding,
                contract.MaxStanding,
                Outcomes.Positive(contract.GivesReputation),
                Outcomes.OfReputation(contract.GivesReputation));
            foreach (var area in contract.Areas)
            {
                rows.Add(StoreTables.ContractAreas, contract.Id, area);
            }

            foreach (var pool in contract.Pools)
            {
                rows.Add(StoreTables.ContractPools, contract.Id, pool.Pool, pool.Chance);
            }
        }

        foreach (var area in contracts.Areas)
        {
            rows.Add(StoreTables.Areas, area.Area, area.Place);
        }
    }
}
