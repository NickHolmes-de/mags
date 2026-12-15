using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Audio;

namespace Mags.App;

/// <summary>
/// The microphone picked on the Audio page (docs/voice-listening.md "The Audio"): the connected devices, with the one
/// the settings name, and the device kept, or Windows' default. A pick is kept only when it names a device listed as
/// connected (LOCAL-13). No device's name or ID is logged. Called on the dispatcher.
/// </summary>
/// <param name="kind">Which device it is, with its setting, its message and its log's words.</param>
/// <param name="devices">Lists the connected devices; null when Windows can't list them.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class DeviceSetting(
    DeviceKind kind,
    SettingsStore store,
    Func<IReadOnlyList<AudioDevice>?> devices,
    Action<AppMessage> send,
    AppLog log)
{
    // The list last sent, so that one that says nothing new is not sent again.
    private (IReadOnlyList<DeviceOption>? Devices, string? Picked)? _sent;

    /// <summary>A window connected: the list is sent to it next whatever was sent before.</summary>
    public void Connected() => _sent = null;

    /// <summary>Sends the window the connected devices and the one picked, unless they are what was last sent.</summary>
    public void SendDevices(Settings settings)
    {
        var shown = Shown(devices(), settings);
        if (_sent is { } sent && Same(sent, shown))
        {
            return;
        }

        _sent = shown;
        send(kind.Message(shown.Devices, shown.Picked));
    }

    /// <summary>
    /// Keeps <paramref name="id"/> when it is connected, or forgets the one picked with null, so that Windows' default
    /// is used; the settings written, or null when nothing was written: it was refused, already held, or they can't be
    /// written. The window is sent the list either way.
    /// </summary>
    public Settings? Set(string? id, Settings settings)
    {
        // Sent whatever was sent before, so that the window's list goes back to the device in use after a refusal.
        _sent = null;
        var listed = devices();
        Settings? changed = null;
        if (id == kind.Picked(settings))
        {
            // Asked for what is held, as a pick that raced the console's: only answered.
        }
        else if (id is not null && listed?.Any(device => device.Id == id) != true)
        {
            log.Info($"The {kind.What} picked was not kept, since it is not connected");
        }
        else if ((changed = store.Update(current => kind.With(current, id))) is null)
        {
            log.Warning($"The {kind.What} was not kept, since the settings can't be written");
        }
        else
        {
            log.Info(id is null ? $"The app uses Windows' default {kind.What}" : $"The app uses the {kind.What} picked");
        }

        var shown = Shown(listed, changed ?? settings);
        _sent = shown;
        send(kind.Message(shown.Devices, shown.Picked));
        return changed;
    }

    private (IReadOnlyList<DeviceOption>? Devices, string? Picked) Shown(IReadOnlyList<AudioDevice>? listed, Settings settings) => (
        listed?.Select(device => new DeviceOption(device.Id, device.Name, device.IsDefault)).ToList(),
        kind.Picked(settings));

    private static bool Same((IReadOnlyList<DeviceOption>? Devices, string? Picked) one, (IReadOnlyList<DeviceOption>? Devices, string? Picked) other) =>
        one.Picked == other.Picked
        && (one.Devices, other.Devices) switch
        {
            (null, null) => true,
            ({ } first, { } second) => first.SequenceEqual(second),
            _ => false,
        };
}

/// <summary>
/// A device the Audio page picks: its words in the log, its setting, and the message that lists it.
/// </summary>
/// <param name="What">The device's words in the log, as "microphone".</param>
/// <param name="Picked">The setting's ID; null for Windows' default.</param>
/// <param name="With">The settings with the ID set.</param>
/// <param name="Message">The message that lists the devices and the one picked.</param>
internal sealed record DeviceKind(
    string What,
    Func<Settings, string?> Picked,
    Func<Settings, string?, Settings> With,
    Func<IReadOnlyList<DeviceOption>?, string?, AppMessage> Message)
{
    /// <summary>The microphone push-to-talk opens.</summary>
    public static readonly DeviceKind Microphone = new(
        "microphone",
        settings => settings.Microphone,
        (settings, id) => settings with { Microphone = id },
        (listed, picked) => new AppMessage.Microphones(listed, picked));
}
