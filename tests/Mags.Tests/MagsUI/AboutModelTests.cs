using Mags.Protocol;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class AboutModelTests
{
    private readonly List<AboutLink> _links = [];
    private string? _notices = "THIRD-PARTY NOTICES\n\nfirst\nsecond";
    private int _reads;
    private readonly AboutModel _model;

    public AboutModelTests()
    {
        _model = new AboutModel("0.4.1+abc1234", () =>
        {
            _reads++;
            return _notices;
        });
        _model.LinkRequested += _links.Add;
    }

    [Fact]
    public void Title_IsAboutAndLast()
    {
        Assert.Equal("About", _model.Title);
        Assert.Equal(SettingsPage.About, Enum.GetValues<SettingsPage>()[^1]);
    }

    [Fact]
    public void Version_IsAsStamped() => Assert.Equal("Version 0.4.1+abc1234", _model.Version);

    [Fact]
    public void Links_EachButton_AsksForItsLinkByName()
    {
        _model.OpenIssues.Execute(null);
        _model.OpenRepository.Execute(null);

        Assert.Equal([AboutLink.Issues, AboutLink.Repository], _links);
    }

    [Fact]
    public void Address_EachLink_IsAFixedHttpsAddressOfTheRepository()
    {
        foreach (var link in Enum.GetValues<AboutLink>())
        {
            var address = AboutLinks.Address(link);

            Assert.Equal(Uri.UriSchemeHttps, address.Scheme);
            Assert.Equal("github.com", address.Host);
            Assert.StartsWith("/NickHolmes-de/mags", address.AbsolutePath, StringComparison.Ordinal);
        }

        Assert.Equal("https://github.com/NickHolmes-de/mags", AboutLinks.Address(AboutLink.Repository).AbsoluteUri);
        Assert.Equal("https://github.com/NickHolmes-de/mags/issues", AboutLinks.Address(AboutLink.Issues).AbsoluteUri);
    }

    [Fact]
    public void ShowLinkOutcome_NotOpened_SaysSoWithTheAddressUntilALinkOpens()
    {
        Assert.Equal("", _model.LinkNote);

        _model.ShowLinkOutcome(AboutLink.Issues, opened: false);

        Assert.EndsWith("https://github.com/NickHolmes-de/mags/issues", _model.LinkNote, StringComparison.Ordinal);

        _model.ShowLinkOutcome(AboutLink.Repository, opened: true);

        Assert.Equal("", _model.LinkNote);
    }

    [Fact]
    public void ShowLicences_ShowsTheFilesLinesReadOnce()
    {
        Assert.False(_model.NoticesShown);
        Assert.Empty(_model.Notices);

        _model.ShowLicences.Execute(null);
        _model.ShowLicences.Execute(null);

        Assert.True(_model.NoticesShown);
        Assert.Equal(["THIRD-PARTY NOTICES", "", "first", "second"], _model.Notices);
        Assert.Equal(1, _reads);
        Assert.Equal("", _model.NoticesNote);
    }

    [Fact]
    public void ShowLicences_TheFileMissing_SaysSoAndReadsAgainNextTime()
    {
        _notices = null;

        _model.ShowLicences.Execute(null);

        Assert.False(_model.NoticesShown);
        Assert.Contains("THIRD-PARTY-NOTICES.txt is missing", _model.NoticesNote, StringComparison.Ordinal);

        _notices = "back";
        _model.ShowLicences.Execute(null);

        Assert.True(_model.NoticesShown);
        Assert.Equal("", _model.NoticesNote);
    }

    [Fact]
    public void Credits_EachWorkNamed_HasASectionInTheNoticesFile()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoFiles.Root(), NoticesFile.Name));
        var headings = lines.Where((_, i) => i > 0 && lines[i - 1] == new string('=', 80)).ToList();

        foreach (var credit in AboutModel.Credits)
        {
            foreach (var part in credit.Name.Split(" and "))
            {
                Assert.True(headings.Any(heading => heading.Contains(part, StringComparison.Ordinal)), $"No section of the notices names {part}");
            }
        }
    }
}
