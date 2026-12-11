using Mags.App;
using Mags.Logging;
using Mags.Voice.Buttons;

namespace Mags.Tests.App;

/// <summary>
/// The settings file keeps a push-to-talk button flat, as it did before <see cref="PushToTalkButton"/> was a union, so
/// that a file written then reads to the right case and is written back byte for byte (#246).
/// </summary>
public sealed class SettingsButtonsTests : IDisposable
{
    /// <summary>A file as the app wrote it with a key as the private button and a controller's as the shared one.</summary>
    private const string KeyAndController = """
        {
          "startWithWindows": true,
          "debug": false,
          "gameFolder": null,
          "privateButton": {
            "kind": "Key",
            "scanCode": 29,
            "extended": true,
            "vendorId": 0,
            "productId": 0,
            "devicePath": null,
            "usage": 0
          },
          "sharedButton": {
            "kind": "Controller",
            "scanCode": 0,
            "extended": false,
            "vendorId": 48879,
            "productId": 51966,
            "devicePath": "\\\\?\\HID#VID_BEEF\u0026PID_CAFE#2",
            "usage": 5
          },
          "muteKey": "f13",
          "callouts": true,
          "debriefs": true,
          "remarks": true
        }
        """;

    /// <summary>A file with no private button, and a controller's with no device path as the shared one.</summary>
    private const string ControllerWithoutPath = """
        {
          "startWithWindows": true,
          "debug": false,
          "gameFolder": null,
          "privateButton": null,
          "sharedButton": {
            "kind": "Controller",
            "scanCode": 0,
            "extended": false,
            "vendorId": 48879,
            "productId": 51966,
            "devicePath": null,
            "usage": 7
          },
          "muteKey": "f13",
          "callouts": true,
          "debriefs": true,
          "remarks": true
        }
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("settings-").FullName;
    private readonly AppLog _log = new(TextWriter.Null, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void AKeyAndAControllersButton_ReadToTheirCases_AndWriteBackUnchanged()
    {
        var (settings, written) = ReadAndWriteBack(KeyAndController);

        Assert.Equal(new KeyButton(0x1D, Extended: true), settings.PrivateButton?.Value);
        Assert.Equal(new ControllerButton(0xBEEF, 0xCAFE, @"\\?\HID#VID_BEEF&PID_CAFE#2", 5), settings.SharedButton?.Value);
        Assert.Equal(File(KeyAndController), written);
    }

    [Fact]
    public void NoButtonAndAControllersWithoutItsPath_ReadToTheirCases_AndWriteBackUnchanged()
    {
        var (settings, written) = ReadAndWriteBack(ControllerWithoutPath);

        Assert.Null(settings.PrivateButton);
        Assert.Equal(new ControllerButton(0xBEEF, 0xCAFE, null, 7), settings.SharedButton?.Value);
        Assert.Equal(File(ControllerWithoutPath), written);
    }

    /// <summary>The file as the serialiser writes it, with the platform's line breaks.</summary>
    private static string File(string text) => text.ReplaceLineEndings();

    private (Settings Settings, string Written) ReadAndWriteBack(string text)
    {
        var path = Path.Combine(_folder, SettingsStore.FileName);
        System.IO.File.WriteAllText(path, File(text));
        var store = new SettingsStore(path, _log);

        var settings = store.Load();
        Assert.True(store.Save(settings));
        return (settings, System.IO.File.ReadAllText(path));
    }
}
