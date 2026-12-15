using Mags.App;
using Mags.Logging;

namespace Mags.Tests.App;

public sealed class AppPartsTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly AppLog _log;

    public AppPartsTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _logText.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void TryAcquire_ASecondTime_GivesNull()
    {
        var name = @"Local\Mags.Tests." + Guid.NewGuid();

        using var first = SingleInstance.TryAcquire(name);
        using var second = SingleInstance.TryAcquire(name);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public void TryAcquire_AfterTheFirstEnds_GivesTheGuardAgain()
    {
        var name = @"Local\Mags.Tests." + Guid.NewGuid();
        SingleInstance.TryAcquire(name)!.Dispose();

        using var again = SingleInstance.TryAcquire(name);

        Assert.NotNull(again);
    }

    [Fact]
    public void Tooltip_ByState_NamesTheStateAndTheChannel()
    {
        Assert.Equal("Mags: waiting for the game", ((AppStatus)new Idle()).Tooltip);
        Assert.Equal("Mags: recording (LIVE)", ((AppStatus)new Recording("LIVE")).Tooltip);
        Assert.Equal("Mags: recording", ((AppStatus)new Recording()).Tooltip);
    }

    [Fact]
    public void Apply_Wanted_WritesTheQuotedPathOnceAndAgainWhenItMoved()
    {
        var key = new FakeRunKey();
        var startup = new StartWithWindows(key, @"C:\One\Mags.exe", _log);

        Assert.True(startup.Apply(wanted: true));
        Assert.Equal("\"C:\\One\\Mags.exe\"", key.Value);

        var moved = new StartWithWindows(key, @"C:\Two\Mags.exe", _log);
        moved.Apply(wanted: true);
        Assert.Equal("\"C:\\Two\\Mags.exe\"", key.Value);
        Assert.Contains("updated", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_NotWanted_RemovesTheValueAndNeverWritesIt()
    {
        var key = new FakeRunKey { Value = "\"C:\\One\\Mags.exe\"" };
        var startup = new StartWithWindows(key, @"C:\One\Mags.exe", _log);

        startup.Apply(wanted: false);

        Assert.Null(key.Value);
    }

    [Fact]
    public void Apply_WantedWithTheOldValue_DeletesTheOldValueAndWritesTheNewOne()
    {
        var key = new FakeRunKey();
        key.Values[StartWithWindows.OldValueName] = "\"C:\\Old\\Quartermaster.exe\"";
        var startup = new StartWithWindows(key, @"C:\One\Mags.exe", _log);

        Assert.True(startup.Apply(wanted: true));

        Assert.Equal([StartWithWindows.ValueName], key.Values.Keys);
        Assert.Equal("\"C:\\One\\Mags.exe\"", key.Value);
        Assert.Contains("old name was deleted", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_NotWantedWithTheOldValue_DeletesTheOldValueOnly()
    {
        var key = new FakeRunKey();
        key.Values[StartWithWindows.OldValueName] = "\"C:\\Old\\Quartermaster.exe\"";
        var startup = new StartWithWindows(key, @"C:\One\Mags.exe", _log);

        Assert.True(startup.Apply(wanted: false));

        Assert.Empty(key.Values);
    }

    [Fact]
    public void Apply_TheOldValueCantBeDeleted_StillWritesTheNewOne()
    {
        var key = new FakeRunKey();
        key.Values[StartWithWindows.OldValueName] = "\"C:\\Old\\Quartermaster.exe\"";
        var refusing = new OldValueRefusingRunKey(key);

        Assert.True(new StartWithWindows(refusing, @"C:\One\Mags.exe", _log).Apply(wanted: true));

        Assert.Equal("\"C:\\One\\Mags.exe\"", key.Value);
        Assert.Contains("old name can't be deleted: UnauthorizedAccessException", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_TheKeyRefuses_IsLoggedByTypeAndGivesFalse()
    {
        var startup = new StartWithWindows(new RefusingRunKey(), @"C:\One\Mags.exe", _log);

        Assert.False(startup.Apply(wanted: true));
        Assert.Contains("UnauthorizedAccessException", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_NoFile_GivesTheDefaults()
    {
        var settings = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load();

        Assert.True(settings.StartWithWindows);
        Assert.False(settings.Debug);
        Assert.Null(settings.GameFolder);
    }

    [Fact]
    public void Save_ThenLoad_GivesTheSameSettingsAndLeavesNoTemporaryFile()
    {
        var path = Path.Combine(_folder, SettingsStore.FileName);
        var store = new SettingsStore(path, _log);

        Assert.True(store.Save(new Settings { StartWithWindows = false, Debug = true, GameFolder = @"D:\Games\LIVE" }));
        var loaded = store.Load();

        Assert.False(loaded.StartWithWindows);
        Assert.True(loaded.Debug);
        Assert.Equal(@"D:\Games\LIVE", loaded.GameFolder);
        Assert.Equal([path], Directory.GetFiles(_folder));
    }

    [Fact]
    public void Load_ABrokenFile_GivesTheDefaultsLogsTheTypeAndLeavesTheFile()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, SettingsStore.FileName);
        File.WriteAllText(path, "{ not json");

        var settings = new SettingsStore(path, _log).Load();

        Assert.True(settings.StartWithWindows);
        Assert.Contains("JsonException", _logText.ToString(), StringComparison.Ordinal);
        Assert.Equal("{ not json", File.ReadAllText(path));
    }

    [Fact]
    public void Update_AFileHeldByAnotherProgram_WritesNothingAndGivesNull()
    {
        var path = Path.Combine(_folder, SettingsStore.FileName);
        var store = new SettingsStore(path, _log, _ => { });
        store.Save(new Settings { StartWithWindows = false, GameFolder = @"D:\Games\LIVE" });
        var before = File.ReadAllText(path);

        // A sharing violation, as an antivirus or backup tool holding the file gives, for longer than the retry.
        Settings? changed;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            changed = store.Update(settings => settings with { Debug = true });
            Assert.Null(store.Read());
        }

        Assert.Null(changed);
        Assert.Equal(before, File.ReadAllText(path));
        Assert.Contains("The settings can't be read: IOException", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Update_AFileHeldForAMoment_ReadsItAgainAndKeepsTheOtherSettings()
    {
        var path = Path.Combine(_folder, SettingsStore.FileName);
        FileStream? held = null;
        List<TimeSpan> waits = [];

        // The file is released during the store's wait, so that the release never races the retry.
        var store = new SettingsStore(path, _log, wait =>
        {
            waits.Add(wait);
            held?.Dispose();
        });
        store.Save(new Settings { StartWithWindows = false, GameFolder = @"D:\Games\LIVE" });

        Settings? changed;
        using (held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            changed = store.Update(settings => settings with { Debug = true });
        }

        Assert.Equal([TimeSpan.FromMilliseconds(100)], waits);
        Assert.NotNull(changed);
        Assert.True(store.Load().Debug);
        Assert.Equal(@"D:\Games\LIVE", store.Load().GameFolder);
    }

    [Fact]
    public void Update_AFileThatIsNotSettings_IsReplaced()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, SettingsStore.FileName);
        File.WriteAllText(path, "{ not json");

        var changed = new SettingsStore(path, _log).Update(settings => settings with { Debug = true });

        Assert.NotNull(changed);
        Assert.True(new SettingsStore(path, _log).Load().Debug);
    }

    [Fact]
    public void Load_AFileThatStillHoldsTheVoiceSwitch_ReadsTheRestWithoutError()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, SettingsStore.FileName);
        File.WriteAllText(path, """{ "startWithWindows": false, "voice": true, "muteKey": "f14" }""");

        var settings = new SettingsStore(path, _log).Load();

        Assert.False(settings.StartWithWindows);
        Assert.Equal("f14", settings.MuteKey);
        Assert.DoesNotContain("JsonException", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_AFileThatStillHoldsTheSilentModeAndThePlaybackDevice_ReadsTheRest_AndAnUpdateDropsThem()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, SettingsStore.FileName);
        File.WriteAllText(path, """{ "startWithWindows": false, "silentMode": true, "playbackDevice": "{0.0.0.00000000}.{b}", "muteKey": "f14" }""");
        var store = new SettingsStore(path, _log);

        var settings = store.Load();
        store.Update(current => current with { Debug = true });

        Assert.False(settings.StartWithWindows);
        Assert.Equal("f14", settings.MuteKey);
        Assert.DoesNotContain("JsonException", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("silentMode", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.DoesNotContain("playbackDevice", File.ReadAllText(path), StringComparison.Ordinal);
    }

    private sealed class RefusingRunKey : IRunKey
    {
        public string? Get(string name) => null;

        public void Set(string name, string value) => throw new UnauthorizedAccessException("Refused.");

        public void Remove(string name) => throw new UnauthorizedAccessException("Refused.");
    }

    /// <summary>A Run key that refuses to delete the value under the app's old name, and is otherwise <paramref name="key"/>.</summary>
    private sealed class OldValueRefusingRunKey(FakeRunKey key) : IRunKey
    {
        public string? Get(string name) => key.Get(name);

        public void Set(string name, string value) => key.Set(name, value);

        public void Remove(string name)
        {
            if (name == StartWithWindows.OldValueName)
            {
                throw new UnauthorizedAccessException("Refused.");
            }

            key.Remove(name);
        }
    }
}
