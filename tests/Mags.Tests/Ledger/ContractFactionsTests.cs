using Mags.Ledger;

namespace Mags.Tests.Ledger;

/// <summary>The stores are made up; the IDs are GUIDs of no contract of the game's.</summary>
public class ContractFactionsTests
{
    private const string Bounty = "0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
    private const string Delivery = "2d3e4f5a-6b7c-4d8e-9f0a-1b2c3d4e5f6a";
    private const string Twin = "3e4f5a6b-7c8d-4e9f-0a1b-2c3d4e5f6a7b";

    private static readonly ContractFactions Stores = new(
    [
        ("LIVE",
        [
            new StoreContract(Bounty, "Example_Bounty_Hard", "Example Security"),
            new StoreContract(Delivery, "Example_Delivery", "Example Haulers"),
            new StoreContract(Twin, "Example_Delivery", "Other Haulers"),
            new StoreContract("4f5a6b7c-8d9e-4f0a-1b2c-3d4e5f6a7b8c", "Example_Unnamed", null),
        ]),
        ("PTU",
        [
            new StoreContract(Bounty, "Example_Bounty_Hard", "Example Security Renamed"),
            new StoreContract("5a6b7c8d-9e0f-4a1b-2c3d-4e5f6a7b8c9d", "Example_New", "New Faction"),
        ]),
    ]);

    [Fact]
    public void Of_ByTheDefinitionsId_IsItsChannelsStoresFaction()
    {
        Assert.Equal("Example Security Renamed", Stores.Of("PTU", Bounty, "Example_Bounty_Hard"));
        Assert.Equal("Example Security", Stores.Of("LIVE", Bounty.ToUpperInvariant(), null));
    }

    [Fact]
    public void Of_AContractItsChannelsStoreLacks_IsTheNextStoresInTheirOrder()
    {
        Assert.Equal("New Faction", Stores.Of("LIVE", "5a6b7c8d-9e0f-4a1b-2c3d-4e5f6a7b8c9d", null));
        Assert.Equal("Example Security", Stores.Of(null, Bounty, null));
    }

    [Fact]
    public void Of_WithNoId_IsByTheDefinitionsNameWhereItStandsForOneContract()
    {
        Assert.Equal("Example Security", Stores.Of("LIVE", null, "Example_Bounty_Hard"));
    }

    [Fact]
    public void Of_ANameThatStandsForTwoContracts_IsNone()
    {
        Assert.Null(Stores.Of("LIVE", null, "Example_Delivery"));
    }

    [Fact]
    public void Of_AContractNoStoreKnows_IsNone()
    {
        Assert.Null(Stores.Of("LIVE", "6b7c8d9e-0f1a-4b2c-3d4e-5f6a7b8c9d0e", "Example_Unknown"));
        Assert.Null(Stores.Of("LIVE", null, null));
        Assert.Null(ContractFactions.None.Of("LIVE", Bounty, "Example_Bounty_Hard"));
    }

    [Fact]
    public void Of_AContractWhoseHandlerNamesNoFaction_IsNone()
    {
        Assert.Null(Stores.Of("LIVE", "4f5a6b7c-8d9e-4f0a-1b2c-3d4e5f6a7b8c", null));
    }
}
