using Mags.App;

namespace Mags.Tests.App;

public sealed class RemarkSwitchTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void Wanted_NeedsTheRemarksOnAndNoMute(bool switchedOn, bool muted, bool wanted) =>
        Assert.Equal(wanted, RemarkSwitch.Wanted(switchedOn, muted));
}
