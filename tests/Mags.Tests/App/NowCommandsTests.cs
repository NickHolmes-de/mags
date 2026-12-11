using System.Text.Json;
using Mags.App;
using Mags.Game.Bindings;
using Mags.Ledger;
using Mags.Logging;
using Mags.Store.Queries;
using Mags.Tests.Game.Bindings;
using Mags.Voice.Llm;
using Mags.Voice.Phrases;

namespace Mags.Tests.App;

/// <summary>
/// The view <c>commands</c> over the table <see cref="NowAdapter"/> writes from <see cref="PhraseList.Keys"/>
/// (docs/crew-member-query.md "The Views"): each fixed phrase, where the key-bindings screen shows its action, whether
/// it has a key, and whether that is from the player's bindings or the defaults.
/// </summary>
public sealed class NowCommandsTests : IDisposable
{
    // Made-up phrases for the sample table's actions: the landing gear is bound by default, the mining laser is not,
    // and the barrel roll is in no table.
    private static readonly FixedPhrase Gear = new("toggle landing gear", ["landing gear"], "spaceship_movement", "v_toggle_landing_system");
    private static readonly FixedPhrase Laser = new("switch laser", ["laser"], "spaceship_mining", "v_toggle_mining_laser_type");
    private static readonly FixedPhrase Missing = new("do a barrel roll", [], "spaceship_movement", "v_barrel_roll");

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly CrewStore _store = CrewStore.Open();
    private readonly QueryConnection _connection;
    private readonly StoreQueryTool _tool;

    public NowCommandsTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _connection = QueryViews.Open(_store.Databases);
        _tool = new StoreQueryTool(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        _store.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    private ActionBindings Defaults() => ActionBindings.Merge(BindingSamples.Defaults, new Dictionary<ActionId, PlayerRebind>(), _log);

    /// <summary>The columns and rows of <c>SELECT *</c> from the view, as the query tool sends them.</summary>
    private (string[] Columns, List<string?[]> Rows) Read(CommandKeys? commands)
    {
        _store.Write(NowAdapter.Rows(new TripNow(null, false, null, null, null, null), places: null, commands: commands));
        var run = _tool.Run("SELECT * FROM commands");
        Assert.Null(run.Refused);
        using var json = JsonDocument.Parse(run.Json);
        var columns = json.RootElement.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!).ToArray();
        var rows = json.RootElement.GetProperty("rows").EnumerateArray()
            .Select(row => row.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Null ? null : v.ToString()).ToArray())
            .ToList();
        return (columns, rows);
    }

    [Fact]
    public void Commands_TheDefaults_GivesEachPhraseBoundOrNot_WithWhereTheScreenShowsIt()
    {
        var (columns, rows) = Read(new CommandKeys(PhraseList.Keys([Gear, Laser, Missing], Defaults()), Players: false));

        Assert.Equal(["phrase", "category", "action", "bound", "bindings"], columns);
        Assert.Equal(3, rows.Count);
        Assert.Equal(["toggle landing gear", "yes", "default"], [rows[0][0], rows[0][3], rows[0][4]]);
        Assert.Equal(["switch laser", "Vehicles - Mining", "Switch Mining Laser", "no", "default"], rows[1]);
        Assert.Equal(["do a barrel roll", null, null, "no", "default"], rows[2]);
    }

    [Fact]
    public void Commands_ThePlayersBindings_GivesTheirKeys_AndSaysWhose()
    {
        // The player cleared the landing gear's key, and bound the mining laser.
        var players = ActionBindings.Merge(
            BindingSamples.Defaults,
            new Dictionary<ActionId, PlayerRebind>
            {
                [new ActionId("spaceship_movement", "v_toggle_landing_system")] = new("kb1_ ", "tap"),
                [new ActionId("spaceship_mining", "v_toggle_mining_laser_type")] = new("kb1_lalt+l", "press"),
            },
            _log);

        var (_, rows) = Read(new CommandKeys(PhraseList.Keys([Gear, Laser], players), Players: true));

        Assert.Equal([["toggle landing gear", "no", "player"], ["switch laser", "yes", "player"]], rows.Select(row => new[] { row[0], row[3], row[4] }));
    }

    [Fact]
    public void Commands_TheRealPhrasesUnderTheDefaults_LeaveElevenUnbound()
    {
        var defaults = ActionBindings.Merge(DefaultActions.All, new Dictionary<ActionId, PlayerRebind>(), _log);

        var (_, rows) = Read(new CommandKeys(PhraseList.Keys(PhraseTable.Commands, defaults), Players: false));

        Assert.Equal(PhraseTable.Commands.Count, rows.Count);
        Assert.Equal(11, rows.Count(row => row[3] == "no"));
        Assert.Equal(PhraseList.Unbound(PhraseTable.Commands, defaults).Select(u => u.Phrase), rows.Where(row => row[3] == "no").Select(row => row[0]));
        Assert.Contains(["deploy landing gear", "Flight - Movement", "Landing System (Deploy)", "no", "default"], rows);
    }

    [Fact]
    public void Commands_NoneGiven_HasNoRow() => Assert.Empty(Read(null).Rows);
}
