using System.Text.Json;
using Mags.App;
using Mags.Ledger;
using Mags.Store.Queries;
using Mags.Voice.Llm;

namespace Mags.Tests.App;

/// <summary>
/// The view <c>contracts_now</c> over the table <see cref="NowAdapter"/> writes from the contracts held (docs/crew-member-query.md
/// "The Views"): each one's faction by the order of docs/ledger-runs.md "A Contract's Faction", its difficulty and the minutes since it was taken.
/// </summary>
public sealed class NowContractsTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private const string DefinitionId = "1c2d3e4f-5a6b-4c7d-8e9f-0a1b2c3d4e5f";

    private readonly CrewStore _store = CrewStore.Open();
    private readonly QueryConnection _connection;
    private readonly StoreQueryTool _tool;

    public NowContractsTests()
    {
        _connection = QueryViews.Open(_store.Databases);
        _tool = new StoreQueryTool(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        _store.Dispose();
    }

    /// <summary>The columns and rows of <c>SELECT *</c> from the view, as the query tool sends them.</summary>
    private (string[] Columns, List<string?[]> Rows) Read(HeldContracts? held, ContractFactions? factions)
    {
        _store.Write(NowAdapter.Rows(new TripNow(null, false, null, null, null, null), places: null, contracts: held, factions: factions, time: T0.AddMinutes(30)));
        var run = _tool.Run("SELECT * FROM contracts_now");
        Assert.Null(run.Refused);
        using var json = JsonDocument.Parse(run.Json);
        var columns = json.RootElement.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!).ToArray();
        var rows = json.RootElement.GetProperty("rows").EnumerateArray()
            .Select(row => row.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Null ? null : v.ToString()).ToArray())
            .ToList();
        return (columns, rows);
    }

    [Fact]
    public void ContractsNow_GivesEachContractsFactionDifficultyAndMinutes_NeverItsIdOrDefinition()
    {
        var factions = new ContractFactions([("LIVE", [new StoreContract(DefinitionId, "Example_Bounty_VeryHard", "Example Security")])]);
        var held = new HeldContracts("LIVE",
        [
            new HeldContract(Guid.NewGuid(), "Example_Bounty_VeryHard", DefinitionId, T0.AddMinutes(10)),
            new HeldContract(Guid.NewGuid(), "Courier_Delivery_Easy", null, T0.AddMinutes(25)),
            new HeldContract(Guid.NewGuid(), null, null, T0.AddMinutes(29)),
        ]);

        var (columns, rows) = Read(held, factions);

        Assert.Equal(["faction", "difficulty", "minutes_since_taken", "faction_description"], columns);
        Assert.Equal(3, rows.Count);
        Assert.Equal(["Example Security", "very_hard"], rows[0][..2]);
        Assert.Equal(["Courier", "easy"], rows[1][..2]);
        Assert.Equal([LedgerMeasures.FactionUnknown, null], rows[2][..2]);
        Assert.DoesNotContain(rows, row => row.Any(value => value is not null && (value.Contains("Example_", StringComparison.Ordinal) || value.Contains(DefinitionId, StringComparison.Ordinal))));
        Assert.Equal(["20.0", "5.0", "1.0"], rows.Select(row => row[2]));
    }

    [Fact]
    public void ContractsNow_AFactionTheUniverseKnows_GivesItsDescriptionOnce_AndAnotherNone()
    {
        var universe = new StoreRows(StoreTables.Universe);
        universe.Add(StoreTables.Factions, "FactionReputation_Example", "Example Security", "A made-up security firm.");
        universe.Add(StoreTables.Factions, "FactionReputation_Example_Old", "Example Security", null);
        _store.Write(universe);
        var factions = new ContractFactions([("LIVE", [new StoreContract(DefinitionId, "Example_Bounty_VeryHard", "Example Security")])]);
        var held = new HeldContracts("LIVE",
        [
            new HeldContract(Guid.NewGuid(), "Example_Bounty_VeryHard", DefinitionId, T0.AddMinutes(10)),
            new HeldContract(Guid.NewGuid(), "Courier_Delivery_Easy", null, T0.AddMinutes(25)),
        ]);

        var (_, rows) = Read(held, factions);

        Assert.Equal(["A made-up security firm.", null], rows.Select(row => row[3]));
    }

    [Fact]
    public void ContractsNow_NoContractHeld_HasNoRow()
    {
        Assert.Empty(Read(null, null).Rows);
        Assert.Empty(Read(new HeldContracts("LIVE", []), null).Rows);
    }
}
