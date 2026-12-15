using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class VoiceFilesModelTests
{
    private static readonly AppMessage.DownloadOffer Offer = new(
        7,
        [new OfferedDownload("ggml-base.en.bin", 147_951_465, "huggingface.co")],
        147_951_465);

    private readonly ActionModel _actions = new();
    private readonly VoiceFilesModel _model;

    public VoiceFilesModelTests() => _model = new VoiceFilesModel(_actions);

    [Fact]
    public void Show_AnOffer_ListsEachDownloadWithItsSizeAndHost()
    {
        _model.Show(Offer);

        Assert.Equal(["ggml-base.en.bin, 141 MB, from huggingface.co"], _model.Downloads);
        Assert.StartsWith("Voice needs these downloads, 141 MB in all.", _model.Summary, StringComparison.Ordinal);
        Assert.True(_model.CanDownload);
    }

    [Fact]
    public void Show_NothingOffered_SaysEveryFileIsInPlace()
    {
        _model.Show(Offer with { Downloads = [], TotalBytes = 0 });

        Assert.False(_model.CanDownload);
        Assert.Equal("Every one of voice's files is in place.", _model.Summary);
    }

    [Fact]
    public void Download_ConsentsToTheOfferShownByItsId()
    {
        var asked = new List<int>();
        _model.DownloadRequested += asked.Add;
        _model.Show(Offer);

        _model.Download.Execute(null);

        Assert.Equal([7], asked);
    }

    [Fact]
    public void Download_WhileAnActionRuns_IsDisabledAndSendsNothing()
    {
        var asked = new List<int>();
        _model.DownloadRequested += asked.Add;
        _model.Show(Offer);
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.PickButton));

        _model.Download.Execute(null);

        Assert.False(_model.CanDownload);
        Assert.Empty(asked);
    }

    [Fact]
    public void ActionProgress_OfTheDownloads_ShowsItsPercent()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));
        _actions.Show(new AppMessage.ActionProgress(1, new ActionStep.Share(0.25)));

        Assert.True(_model.Downloading);
        Assert.Equal(25, _model.Percent);
    }

    [Fact]
    public void ActionEnded_TheDownloads_SaysHowAndAsksForTheOfferAgain()
    {
        var wanted = 0;
        _model.OfferWanted += () => wanted++;
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.Downloads, ActionOutcome.CheckFailed));

        Assert.Equal(1, wanted);
        Assert.Equal("In the last downloads, a file was not the one pinned, so it was deleted.", _model.EndText);
    }

    [Fact]
    public void ActionRefused_AnOfferNotCurrent_SaysSoAndAsksForTheOfferAgain()
    {
        var wanted = 0;
        _model.OfferWanted += () => wanted++;

        _actions.Show(new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent));

        Assert.Equal(1, wanted);
        Assert.StartsWith("What is missing changed", _model.EndText, StringComparison.Ordinal);
    }
}
