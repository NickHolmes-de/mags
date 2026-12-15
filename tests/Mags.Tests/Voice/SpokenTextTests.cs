using Mags.Text;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class SpokenTextTests
{
    [Theory]
    [InlineData("DRAK_Cutlass_Black", "Cutlass Black")]
    [InlineData("MISC_Prospector", "Prospector")]
    [InlineData("Cutlass_Black", "Cutlass Black")]
    [InlineData("⁦ANVL_Hornet⁩", "Hornet")]
    public void ShipName_DropsTheMakersCodeAndTheUnderscores(string shipClass, string name) =>
        Assert.Equal(name, SpokenText.ShipName(shipClass));

    [Fact]
    public void Name_CutsAtSixtyFourCharacters()
    {
        var name = SpokenText.Name(new string('a', 100) + "​");

        Assert.Equal(GameText.LongestName, name.Length);
    }

    [Fact]
    public void Sentences_SplitsAtEachStop()
    {
        var sentences = SpokenText.Sentences("Contract run done. Profit twelve thousand! Well? ");

        Assert.Equal(["Contract run done.", "Profit twelve thousand!", "Well?"], sentences);
    }
}
