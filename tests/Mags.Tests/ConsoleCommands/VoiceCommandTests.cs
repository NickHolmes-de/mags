using Mags.App;
using Mags.ConsoleCommands;
using Mags.Game.Bindings;
using Mags.Logging;
using Mags.Tests.Game.Bindings;
using Mags.Voice.Buttons;
using Mags.Voice.Phrases;

namespace Mags.Tests.ConsoleCommands;

public sealed class VoiceCommandTests : IDisposable
{
    private static readonly PushToTalkButton RightCtrl = PushToTalkButton.Key(0x1D, extended: true);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly StringWriter _logText = new();
    private readonly StringWriter _output = new();
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly ActionBindings _bindings;
    private readonly FakePicker _picker = new();

    public VoiceCommandTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        _bindings = ActionBindings.Merge(BindingSamples.Defaults, new Dictionary<ActionId, PlayerRebind>(), _log);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
        _output.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    // Made-up phrases for the sample table's actions: the landing gear and flight ready are bound by default, the
    // mining laser is not.
    private static readonly FixedPhrase Gear = new("toggle landing gear", ["landing gear"], "spaceship_movement", "v_toggle_landing_system");
    private static readonly FixedPhrase Ready = new("flight ready", [], "spaceship_general", "v_flightready");
    private static readonly FixedPhrase Laser = new("switch laser", ["laser type", "laser"], "spaceship_mining", "v_toggle_mining_laser_type");

    [Fact]
    public void Check_EveryActionBound_SaysSo()
    {
        Assert.Equal(0, VoiceCommand.Check([Gear, Ready], _bindings, players: false, _output));

        var text = _output.ToString();
        Assert.Contains("With the game's default bindings", text, StringComparison.Ordinal);
        Assert.Contains("Every fixed phrase's action has a key.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_SomeUnbound_ListsEachWithItsVariantsOnOneLineAndExitsZero()
    {
        Assert.Equal(0, VoiceCommand.Check([Gear, Laser, Ready], _bindings, players: true, _output));

        var text = _output.ToString();
        Assert.Contains("With your bindings", text, StringComparison.Ordinal);
        Assert.Contains("1 of 3 fixed phrases", text, StringComparison.Ordinal);
        Assert.Contains(
            "  switch laser (laser type, laser): Vehicles - Mining > Switch Mining Laser [spaceship_mining / v_toggle_mining_laser_type]" + Environment.NewLine,
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("toggle landing gear", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_TheBindingsThePlayerChanged_AreTheOnesChecked()
    {
        var rebinds = new Dictionary<ActionId, PlayerRebind>
        {
            // The player cleared the landing gear's key, and bound the mining laser.
            [new ActionId("spaceship_movement", "v_toggle_landing_system")] = new("kb1_ ", "tap"),
            [new ActionId("spaceship_mining", "v_toggle_mining_laser_type")] = new("kb1_lalt+l", "press"),
        };
        var players = ActionBindings.Merge(BindingSamples.Defaults, rebinds, _log);

        Assert.Equal(0, VoiceCommand.Check([Gear, Laser, Ready], players, players: true, _output));

        var text = _output.ToString();
        Assert.Contains("  toggle landing gear (landing gear): Flight - Movement > Landing System (Toggle) [spaceship_movement / v_toggle_landing_system]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("switch laser", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_ANameWithAWrittenLineBreak_ShowsASpace()
    {
        var lights = new DefaultAction("lights_controller", "v_lights_on", "", "press", "Lights", @"Headlights\n(Enable)");
        var bindings = ActionBindings.Merge([lights], new Dictionary<ActionId, PlayerRebind>(), _log);

        VoiceCommand.Check([new("lights on", [], "lights_controller", "v_lights_on")], bindings, players: false, _output);

        Assert.Contains("Lights > Headlights (Enable) [", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Check_TheRealPhrases_AreEachInTheTable()
    {
        Assert.Equal(0, VoiceCommand.Check(PhraseTable.Commands, ActionBindings.Merge(DefaultActions.All, new Dictionary<ActionId, PlayerRebind>(), _log), players: false, _output));

        Assert.DoesNotContain("not in the game's actions table", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_APress_KeepsTheButtonAndOtherSettings()
    {
        _store.Save(new Settings { StartWithWindows = false });
        _picker.Picks.Enqueue(new PickedButton(RightCtrl, "Right Ctrl"));

        Assert.Equal(0, await Pick(PushToTalkMode.Shared, string.Empty));

        var settings = _store.Load();
        Assert.Equal(RightCtrl, settings.SharedButton);
        Assert.False(settings.StartWithWindows);
        Assert.Contains("Right Ctrl is the shared push-to-talk button.", _output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Right Ctrl", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_NothingPressed_Exits1()
    {
        Assert.Equal(1, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Null(_store.Load().SharedButton);
    }

    [Fact]
    public async Task Pick_TheOtherModesButton_IsRefused()
    {
        _store.Save(new Settings { PrivateButton = RightCtrl });
        _picker.Picks.Enqueue(new PickedButton(RightCtrl, "Right Ctrl"));

        Assert.Equal(1, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Null(_store.Load().SharedButton);
        Assert.Contains("is the private button already", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_TheMuteKey_IsRefused()
    {
        _picker.Picks.Enqueue(new PickedButton(PushToTalkButton.Key(0x64, extended: false), "F13"));

        Assert.Equal(1, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Contains("is the voice chat's mute key", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_AKeyBoundInTheGame_WarnsAndKeepsIt()
    {
        _picker.Picks.Enqueue(new PickedButton(PushToTalkButton.Key(0x3E, extended: false), "F4"));

        Assert.Equal(0, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Contains("F4 is bound in the game to Cycle camera view", _output.ToString(), StringComparison.Ordinal);
        Assert.NotNull(_store.Load().SharedButton);
    }

    [Fact]
    public async Task Pick_Private_OffersTheSharedOne()
    {
        _picker.Picks.Enqueue(new PickedButton(RightCtrl, "Right Ctrl"));
        var trigger = PushToTalkButton.Controller(0xBEEF, 0xCAFE, "path", 5);
        _picker.Picks.Enqueue(new PickedButton(trigger, "button 5 on a controller BEEF:CAFE"));

        Assert.Equal(0, await Pick(PushToTalkMode.Private, "y\n"));

        var settings = _store.Load();
        Assert.Equal(RightCtrl, settings.PrivateButton);
        Assert.Equal(trigger, settings.SharedButton);
    }

    [Fact]
    public void Clear_ForgetsTheButton()
    {
        _store.Save(new Settings { PrivateButton = RightCtrl, SharedButton = PushToTalkButton.Key(0x1E, extended: true) });

        Assert.Equal(0, VoiceCommand.Clear(PushToTalkMode.Private, _store, _output));

        var settings = _store.Load();
        Assert.Null(settings.PrivateButton);
        Assert.NotNull(settings.SharedButton);
    }

    private Task<int> Pick(PushToTalkMode mode, string input) =>
        VoiceCommand.PickAsync(mode, _picker, _store, () => _bindings, new StringReader(input), _output, TestContext.Current.CancellationToken);

    private sealed class FakePicker : IButtonPicker
    {
        public Queue<PickedButton> Picks { get; } = [];

        public Task<PickedButton?> PickAsync(TimeSpan wait, Func<bool> taking, CancellationToken cancellation) =>
            Task.FromResult(Picks.TryDequeue(out var picked) ? picked : null);

        public string Name(PushToTalkButton button) => button.ToString() ?? "";
    }
}
