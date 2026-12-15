using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class GameDataModelTests
{
    private readonly ActionModel _actions = new();
    private readonly GameDataModel _model;
    private int _requested;

    public GameDataModelTests()
    {
        _model = new GameDataModel(_actions);
        _model.UpdateRequested += () => _requested++;
    }

    [Fact]
    public void Show_StaleStore_SaysBothBuildsAndThatItNeedsUpdating()
    {
        _model.Show(new AppMessage.GameDataState("LIVE", "13220821", "13284307", NeedsUpdate: true));

        Assert.Equal("The game data for LIVE is from build 13220821.", _model.StoreText);
        Assert.Equal("The game is build 13284307.", _model.GameText);
        Assert.StartsWith("Update it", _model.NeedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_NoStoreAndNoGameYet_SaysSo()
    {
        _model.Show(new AppMessage.GameDataState("PTU", null, null, NeedsUpdate: true));

        Assert.Equal("The game data for PTU can't be read, or was never built.", _model.StoreText);
        Assert.Equal("The game's build is known once it has started.", _model.GameText);
    }

    [Fact]
    public void Show_Matching_SaysItMatches()
    {
        _model.Show(new AppMessage.GameDataState("LIVE", "13220821", "13220821", NeedsUpdate: false));

        Assert.Equal("It matches the game.", _model.NeedText);
    }

    [Fact]
    public void Show_StoreButTheGamesBuildNotKnown_SaysNoMatch()
    {
        _model.Show(new AppMessage.GameDataState("LIVE", "13220821", null, NeedsUpdate: false));

        Assert.Equal("", _model.NeedText);
        Assert.Equal("The game's build is known once it has started.", _model.GameText);
    }

    [Fact]
    public void Show_Null_ClearsTheTexts()
    {
        _model.Show(new AppMessage.GameDataState("LIVE", "13220821", null, NeedsUpdate: false));

        _model.Show(null);

        Assert.Equal(("", "", ""), (_model.StoreText, _model.GameText, _model.NeedText));
    }

    [Fact]
    public void Update_WhileAnotherActionRuns_AsksNothing()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        _model.Update.Execute(null);

        Assert.Equal(0, _requested);
        Assert.False(_model.CanAct);
    }

    [Fact]
    public void Update_AsksTheAppAndShowsItRunningUntilItEnds()
    {
        _model.Update.Execute(null);
        Assert.Equal(1, _requested);

        _actions.Show(new AppMessage.ActionStarted(3, ActionKind.UpdateGameData));
        Assert.True(_model.Updating);

        _actions.Show(new AppMessage.ActionEnded(3, ActionKind.UpdateGameData, ActionOutcome.Done));
        Assert.False(_model.Updating);
        Assert.Equal("The game data is updated.", _model.EndText);
    }

    [Theory]
    [InlineData(ActionOutcome.NoGameArchive, "The game's folder holds no Data.p4k")]
    [InlineData(ActionOutcome.Failed, "The update failed")]
    public void EndText_TheUpdatesEnd(ActionOutcome outcome, string start)
    {
        _actions.Show(new AppMessage.ActionEnded(3, ActionKind.UpdateGameData, outcome));

        Assert.StartsWith(start, _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndText_NoGameFolder_SaysHowToGiveOne()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.UpdateGameData, ActionRefusal.NoGameFolder));

        Assert.StartsWith("The game's folder is not found", _model.EndText, StringComparison.Ordinal);
    }
}
