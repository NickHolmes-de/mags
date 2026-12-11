using Mags.GameData.Extraction;
using static Mags.Tests.GameData.Extraction.TestShips;

namespace Mags.Tests.GameData.Extraction;

/// <summary>The ships' extraction over a made-up DataForge database (DEV-7).</summary>
public sealed class ShipsExtractionTests
{
    private readonly TestShips _test = new();
    private readonly Guid _maker;

    public ShipsExtractionTests() => _maker = _test.Manufacturer("ANVL", "Anvil Aerospace");

    private ShipsResult Build()
    {
        var (records, names) = _test.Build();
        return ShipsExtraction.Build(records, names);
    }

    private ExtractedShip Only() => Assert.Single(Build().Ships);

    [Fact]
    public void Build_AShip_GetsItsNamesKindAndCrew()
    {
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, crew: 2);
        _test.Ship("TMBL_Cyclone", "Tumbril Cyclone", _maker, subType: "Vehicle_GroundVehicle");

        var ships = Build().Ships;

        var asgard = ships[0];
        Assert.Equal(("ANVL_Asgard", "Anvil Asgard", ShipsExtraction.Spaceship, "Anvil Aerospace", "Combat", 2), (asgard.Class, asgard.Name, asgard.Kind, asgard.Manufacturer, asgard.Career, asgard.CrewCount));

        // The role's text is a placeholder, which is no name.
        Assert.Null(asgard.Role);
        Assert.Equal(ShipsExtraction.GroundVehicle, ships[1].Kind);
    }

    [Fact]
    public void Build_AShipsDescription_LosesItsMakerAndFocusLinesAndItsSentencesThatHoldADigit()
    {
        _test.Text("vehicle_DescANVL_Asgard", "Manufacturer: Anvil Aerospace\\nFocus: Drop Ship\\n \\nAn armoured drop ship. Its ramp takes a Size 2 vehicle. It flies troops in.");
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker);

        Assert.Equal("An armoured drop ship. It flies troops in.", Only().Description);
    }

    [Fact]
    public void Build_AShipWithoutADescriptionsText_HasNone()
    {
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker);

        Assert.Null(Only().Description);
    }

    [Fact]
    public void Build_CargoGrids_AreSummedInCellsOfOneAndAQuarterMetres()
    {
        var big = _test.Grid("Grid_Big", 6.25f, 11.25f, 5f);
        var small = _test.Grid("Grid_Small", 1.25f, 1.25f, 2.6f);
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(big), new(small)]);

        // 5 × 9 × 4 cells and 1 × 1 × 2, a part cell not counted.
        Assert.Equal(182, Only().CargoScu);
    }

    [Fact]
    public void Build_Tanks_AreSummedByFuel()
    {
        var hydrogen = _test.Tank("HTNK_Test", "FuelTank", 7.8f);
        var quantum = _test.Tank("QTNK_Test", "QuantumFuelTank", 7.7f);
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(hydrogen), new(hydrogen), new(quantum)]);

        var ship = Only();

        Assert.Equal(15.6, ship.HydrogenScu);
        Assert.Equal(7.7, ship.QuantumFuelScu);
        Assert.Null(ship.CargoScu);
        Assert.Null(ship.OreScu);
    }

    [Fact]
    public void Build_AnOreHold_IsTheContainersThatHoldInertMaterials()
    {
        var pod = _test.Container("Cargo_Pod", 800);
        var ice = _test.Container("Ice_Box", 500, inert: false);
        _test.Ship("MISC_Prospector", "MISC Prospector", _maker, loadout: [new(pod), new(pod), new(pod), new(pod), new(ice)]);

        Assert.Equal(32, Only().OreScu);
    }

    [Fact]
    public void Build_TheStockRecordOfAName_IsTheShortestClassThenTheFirstInOrdinalOrder()
    {
        _test.Ship("DRAK_Cutlass_Black_BIS2950", "Drake Cutlass Black", _maker);
        _test.Ship("DRAK_Cutlass_Black", "Drake Cutlass Black", _maker);
        _test.Ship("GAMA_Syulen_Exec_Y", "Syulen Exec", _maker);
        _test.Ship("GAMA_Syulen_Exec_X", "Syulen Exec", _maker);

        var stock = Build().Ships.Where(s => s.Stock).Select(s => s.Class);

        Assert.Equal(["DRAK_Cutlass_Black", "GAMA_Syulen_Exec_X"], stock);
    }

    [Fact]
    public void Build_ANestedLoadout_IsFlattened_KeepingComponentsGunsAndMissiles()
    {
        var gun = _test.Item("KLWE_LaserRepeater_S3", "WeaponGun");
        var shield = _test.Item("SHLD_Test", "Shield");
        var missile = _test.Item("MISL_Test", "Missile");
        var seat = _test.Item("Seat_Test", "Seat");

        // A turret's guns are in its port's nested loadout; a rack's missiles in its own default loadout.
        var turret = _test.Item("Turret_Test", "Turret");
        var rack = _test.Item("Rack_Test", "MissileLauncher", new Entry(missile), new Entry(missile));
        var hydrogen = _test.Tank("HTNK_Test", "FuelTank", 2f);
        var tankMount = _test.Item("Mount_Test", "Misc", new Entry(hydrogen));
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout:
        [
            new(shield),
            new(ClassName: "SHLD_Test"),
            new(turret, Nested: [new(gun), new(gun), new()]),
            new(rack),
            new(seat),
            new(tankMount),
            new(),
        ]);

        var ship = Only();

        Assert.Equal(["SHLD_Test", "SHLD_Test", "KLWE_LaserRepeater_S3", "KLWE_LaserRepeater_S3", "MISL_Test", "MISL_Test", "HTNK_Test"], ship.Loadout);

        // A tank in a nested loadout counts towards the sum.
        Assert.Equal(2, ship.HydrogenScu);
    }

    [Fact]
    public void Build_ANestedLoadoutGiven_TakesThePlaceOfTheItemsOwn()
    {
        var shield = _test.Item("SHLD_Test", "Shield");
        var cooler = _test.Item("COOL_Test", "Cooler");
        var mount = _test.Item("Mount_Test", "Misc", new Entry(shield));
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(mount, Nested: [new(cooler)])]);

        Assert.Equal(["COOL_Test"], Only().Loadout);
    }

    [Theory]
    [InlineData("ANVL_Asgard_PU_AI_CIV")]
    [InlineData("ANVL_Asgard_Template")]
    [InlineData("ANVL_Asgard_Unmanned_Salvage")]
    [InlineData("ANVL_Asgard_Display")]
    [InlineData("SalvageableDebris_Asgard")]
    public void Build_ACopyNoPlayerOwns_IsLeftOut(string copy)
    {
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker);
        _test.Ship(copy, "Anvil Asgard", _maker);

        Assert.Equal("ANVL_Asgard", Only().Class);
    }

    [Fact]
    public void Build_ARecordWithNoName_IsLeftOut()
    {
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker);
        _test.Ship("ANVL_Unnamed", null, _maker);
        _test.Item("SHLD_Test", "Shield");

        Assert.Equal("ANVL_Asgard", Only().Class);
    }

    [Fact]
    public void Build_AnEntryNamingNoRecordAndALoadoutInAFile_AreLeftOutAndCounted()
    {
        var shield = _test.Item("SHLD_Test", "Shield");
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(shield), new(Guid.NewGuid()), new(ClassName: "No_Such_Item")]);
        _test.ShipWithFileLoadout("ANVL_Hawk", "Anvil Hawk", _maker);

        var result = Build();

        Assert.Equal(["SHLD_Test"], result.Ships[0].Loadout);
        Assert.Empty(result.Ships[1].Loadout);
        Assert.Equal((2, 1), (result.MissingRecords, result.EncryptedLoadouts));
    }

    [Fact]
    public void Build_AReferenceToNoRecord_FallsBackToTheEntrysClass()
    {
        _test.Item("SHLD_Test", "Shield");
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(Guid.NewGuid(), ClassName: "SHLD_Test")]);

        var result = Build();

        Assert.Equal(["SHLD_Test"], result.Ships[0].Loadout);
        Assert.Equal(0, result.MissingRecords);
    }

    [Fact]
    public void Build_ALoadoutNamingItsOwnItem_IsFollowedOnce()
    {
        var hydrogen = _test.Tank("HTNK_Test", "FuelTank", 2f);
        var mount = _test.Item("Mount_Loop", "Misc", new Entry(hydrogen), new Entry(ClassName: "Mount_Loop"));
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(mount)]);

        var ship = Only();

        Assert.Equal(2, ship.HydrogenScu);
        Assert.Equal(["HTNK_Test"], ship.Loadout);
    }

    [Fact]
    public void Build_AVehicleRecordLackingAField_IsLeftOutAndCounted()
    {
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker);
        _test.ShipWithoutCrew("ANVL_Hawk", "Anvil Hawk");

        var result = Build();

        Assert.Equal("ANVL_Asgard", Assert.Single(result.Ships).Class);
        Assert.Equal(1, result.UnreadableRecords);
    }

    [Fact]
    public void Build_ANameWhoseRecordsDifferOnAFigure_IsCounted()
    {
        var small = _test.Tank("HTNK_Small", "FuelTank", 19f);
        var large = _test.Tank("HTNK_Large", "FuelTank", 33f);
        _test.Ship("RSI_Taurus", "RSI Taurus", _maker, loadout: [new(small)]);
        _test.Ship("RSI_Taurus_GS", "RSI Taurus", _maker, loadout: [new(large)]);
        _test.Ship("DRAK_Cutlass_Black", "Drake Cutlass Black", _maker, loadout: [new(small)]);
        _test.Ship("DRAK_Cutlass_Black_BIS2950", "Drake Cutlass Black", _maker, loadout: [new(small)]);

        Assert.Equal(1, Build().NamesDisagreeing);
    }
}
