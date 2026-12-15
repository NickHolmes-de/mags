using Mags.Keys;
using Mags.Protocol;
using Mags.Tests.Voice;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class AnthropicKeyModelTests
{
    // Made up, of the key's shape.
    private const string MadeUpKey = "sk-ant-api03-MARKERwindow000000000000";

    private readonly FakeKeyStore _keys = new();
    private readonly List<string> _changed = [];
    private readonly AnthropicKeyModel _model;

    public AnthropicKeyModelTests()
    {
        _model = new AnthropicKeyModel(_keys);
        _model.KeyChanged += _changed.Add;
    }

    [Fact]
    public void Keep_KeyOfItsShape_WritesItClearsTheFieldAndTellsTheApp()
    {
        _model.Key = $"  {MadeUpKey}\r\n";

        _model.Keep.Execute(null);

        Assert.Equal(MadeUpKey, _keys.Keys[ApiKeys.Anthropic]);
        Assert.Equal("", _model.Key);
        Assert.False(_model.CanKeep);
        Assert.Equal([ApiKeys.Anthropic], _changed);
        Assert.Contains("spending limit", _model.Note, StringComparison.Ordinal);
        Assert.DoesNotContain(MadeUpKey, _model.Note, StringComparison.Ordinal);
        Assert.Equal(0, _keys.Reads);
    }

    [Fact]
    public void Keep_KeyOfAnotherShape_KeepsNothingAndClearsTheField()
    {
        _model.Key = "not-a-key-of-the-shape-at-all";

        _model.Keep.Execute(null);

        Assert.Empty(_keys.Keys);
        Assert.Equal("", _model.Key);
        Assert.Empty(_changed);
        Assert.Contains("not the shape", _model.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Keep_StoreRefuses_SaysWhyByTheErrorAloneAndClearsTheField()
    {
        _keys.Failure = 5;
        _model.Key = MadeUpKey;

        _model.Keep.Execute(null);

        Assert.Equal("", _model.Key);
        Assert.Empty(_changed);
        Assert.Equal("The key can't be kept: CredWriteW failed with Windows error 5.", _model.Note);
    }

    [Fact]
    public void Keep_OnlySpaces_KeepsNothingAndClearsTheNote()
    {
        _model.Key = "short";
        _model.Keep.Execute(null);
        _model.Key = "   ";

        Assert.False(_model.CanKeep);
        _model.Keep.Execute(null);

        Assert.Empty(_keys.Keys);
        Assert.Empty(_changed);
        Assert.Equal("", _model.Note);
    }

    [Fact]
    public void Remove_KeySet_DeletesItAndTellsTheApp()
    {
        _keys.Keys[ApiKeys.Anthropic] = MadeUpKey;

        _model.Remove.Execute(null);

        Assert.Empty(_keys.Keys);
        Assert.Equal([ApiKeys.Anthropic], _changed);
        Assert.Equal("The key was removed.", _model.Note);
        Assert.Equal(0, _keys.Reads);
    }

    [Fact]
    public void Remove_NoKeySet_SaysSo()
    {
        _model.Remove.Execute(null);

        Assert.Equal("No key was set.", _model.Note);
        Assert.Equal([ApiKeys.Anthropic], _changed);
    }

    [Fact]
    public void Remove_StoreRefuses_SaysWhyAndDoesNotTellTheApp()
    {
        _keys.Keys[ApiKeys.Anthropic] = MadeUpKey;
        _keys.Failure = 5;

        _model.Remove.Execute(null);

        Assert.Equal("The key can't be removed: CredDeleteW failed with Windows error 5.", _model.Note);
        Assert.Empty(_changed);
    }

    [Fact]
    public void ShowSetup_SaysWhetherAKeyIsSet_AndOffersRemoveUnlessNone()
    {
        Assert.Equal("", _model.StateText);
        Assert.True(_model.CanRemove);

        _model.ShowSetup(State(keySet: true));
        Assert.True(_model.CanRemove);
        Assert.StartsWith("A key is set", _model.StateText, StringComparison.Ordinal);

        _model.ShowSetup(State(keySet: false));
        Assert.False(_model.CanRemove);
        Assert.StartsWith("No key is set", _model.StateText, StringComparison.Ordinal);

        _model.ShowSetup(null);
        Assert.Equal("", _model.StateText);
        Assert.True(_model.CanRemove);
    }

    [Fact]
    public void KeepAndRemove_SayWhetherAKeyIsSetBeforeTheAppDoes()
    {
        _model.Key = MadeUpKey;
        _model.Keep.Execute(null);
        Assert.StartsWith("A key is set", _model.StateText, StringComparison.Ordinal);

        _model.Remove.Execute(null);
        Assert.StartsWith("No key is set", _model.StateText, StringComparison.Ordinal);
        Assert.False(_model.CanRemove);
    }

    [Fact]
    public void Left_ClearsTheFieldAndTheNote()
    {
        _model.Key = "short";
        _model.Keep.Execute(null);
        _model.Key = MadeUpKey;

        _model.Left();

        Assert.Equal("", _model.Key);
        Assert.Equal("", _model.Note);
    }

    private static AppMessage.SetupState State(bool keySet) => new(
        Seen: true, GameTelemetry: true, VoiceFiles: true, PushToTalk: true, AnthropicKey: keySet, GameData: true, Overlay: false);
}
