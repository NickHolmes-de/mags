using Mags.App;
using Mags.GameData.Extraction;
using Mags.Tests.Places;
using Mags.Voice.Phrases;

namespace Mags.Tests.App;

/// <summary>The universe's files are written by their own write from made-up stores (DEV-7).</summary>
public sealed class PromptNameFilesTests : IDisposable
{
    private static readonly ExtractedShip[] Ships =
    [
        new("ANVL_Asgard", "Anvil Asgard", true, "spaceship", "Anvil Aerospace", "Combat", null, 2, 180, null, 15.6, 7.7, 12000, 600, 25, 40, 283.5, []),
    ];

    private readonly string _folder = Directory.CreateTempSubdirectory("names-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Current_AFile_GivesItsPlacesInTheirKindsOrderAndItsShips()
    {
        UniverseFile.Write(UniverseFile.PathFor(_folder, "LIVE"), TestPlaces.Store(), Ships);

        var (names, whole) = new PromptNameFiles(_folder).Current();

        // The stations by name, each once, and no outpost or place the starmap hides.
        Assert.True(whole);
        Assert.Equal(["Asgard"], names.Ships);
        Assert.Equal(["Ostrin II", "Varra", "Lowport", "Corvid Gateway", "Far Yard", "Halden Point", "Kesh Gateway"], names.Places);
    }

    [Fact]
    public void Current_NoFile_GivesNoName()
    {
        var (names, whole) = new PromptNameFiles(_folder).Current();

        Assert.Equal((0, 0, true), (names.Places.Count, names.Ships.Count, whole));
    }

    [Fact]
    public void Current_AFileThatCantBeRead_GivesNoNameOfItAndIsNotWhole()
    {
        Directory.CreateDirectory(Path.Combine(_folder, UniverseFile.FolderName));
        File.WriteAllText(UniverseFile.PathFor(_folder, "LIVE"), "not a database");

        var (names, whole) = new PromptNameFiles(_folder).Current();

        Assert.Equal((0, 0, false), (names.Places.Count, names.Ships.Count, whole));
    }

    [Fact]
    public void Current_AfterAFileIsWritten_GivesItsNames()
    {
        var universe = new PromptNameFiles(_folder);
        var before = universe.Current().Names;
        Assert.Same(before, universe.Current().Names);

        UniverseFile.Write(UniverseFile.PathFor(_folder, "PTU"), TestPlaces.Store() with { Channel = "PTU" }, Ships);

        Assert.Equal(["Asgard"], universe.Current().Names.Ships);
    }

    [Fact]
    public void Current_AFileLockedAfterAWholeRead_KeepsTheLastWholeNamesAndReadsAgainOnceFree()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store(), Ships);
        var universe = new PromptNameFiles(_folder);
        var before = universe.Current().Names;
        UniverseFile.Write(UniverseFile.PathFor(_folder, "PTU"), TestPlaces.Store() with { Channel = "PTU" });

        (PromptNames Names, bool Whole) WhileLocked()
        {
            using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return universe.Current();
        }

        var locked = WhileLocked();
        Assert.Equal((before, false), (locked.Names, locked.Whole));
        Assert.True(universe.Current().Whole);
    }
}
