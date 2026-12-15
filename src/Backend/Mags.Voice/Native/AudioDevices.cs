using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Mags.Voice.Audio;
using static Mags.Voice.Native.WasapiMicrophone;

namespace Mags.Voice.Native;

/// <summary>
/// The capture devices Windows has connected, for the microphone push-to-talk listens on (docs/voice-listening.md "The
/// Audio"). Their names and IDs are shown only in the settings window and kept only in the settings, never logged.
/// </summary>
public static partial class AudioDevices
{
    internal const int Capture = 1;
    internal const int Communications = 2;
    internal const uint Active = 0x1;
    private const uint StgmRead = 0;
    private const ushort VtLpwstr = 31;

    /// <summary><c>PKEY_Device_FriendlyName</c>.</summary>
    private static readonly PropertyKey FriendlyName = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

    /// <summary>
    /// The connected capture devices, in Windows' order, with Windows' default communications device marked; null when
    /// Windows' devices can't be listed.
    /// </summary>
    public static IReadOnlyList<AudioDevice>? Microphones() => Endpoints(Capture, Communications);

    /// <summary>The active endpoints of <paramref name="flow"/>, with the default for <paramref name="role"/> marked.</summary>
    private static List<AudioDevice>? Endpoints(int flow, int role)
    {
        var initialised = CoInitializeEx(0, 0) >= 0;
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        try
        {
            Check(CoCreateInstance(EnumeratorClass, 0, ClsctxAll, EnumeratorInterface, out var enumeratorPointer));
            enumerator = Wrap<IMMDeviceEnumerator>(enumeratorPointer);
            string? defaultId = null;
            if (enumerator.GetDefaultAudioEndpoint(flow, role, out var defaultPointer) >= 0)
            {
                var defaultDevice = Wrap<IMMDevice>(defaultPointer);
                defaultId = Id(defaultDevice);
                Release(defaultDevice);
            }

            Check(enumerator.EnumAudioEndpoints(flow, Active, out var collectionPointer));
            collection = Wrap<IMMDeviceCollection>(collectionPointer);
            Check(collection.GetCount(out var count));
            var devices = new List<AudioDevice>((int)count);
            for (var i = 0u; i < count; i++)
            {
                Check(collection.Item(i, out var devicePointer));
                var device = Wrap<IMMDevice>(devicePointer);
                try
                {
                    if (Id(device) is { } id)
                    {
                        devices.Add(new AudioDevice(id, Name(device) ?? id, id == defaultId));
                    }
                }
                finally
                {
                    Release(device);
                }
            }

            return devices;
        }
        catch (Exception e) when (e is AudioDeviceException or COMException)
        {
            return null;
        }
        finally
        {
            Release(collection);
            Release(enumerator);
            if (initialised)
            {
                CoUninitialize();
            }
        }
    }

    internal static string? Id(IMMDevice device)
    {
        if (device.GetId(out var pointer) < 0 || pointer == 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(pointer);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    private static string? Name(IMMDevice device)
    {
        if (device.OpenPropertyStore(StgmRead, out var storePointer) < 0)
        {
            return null;
        }

        var store = Wrap<IPropertyStore>(storePointer);
        try
        {
            if (store.GetValue(FriendlyName, out var value) < 0)
            {
                return null;
            }

            try
            {
                return value.Type == VtLpwstr && value.Pointer != 0 ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                _ = PropVariantClear(ref value);
            }
        }
        finally
        {
            Release(store);
        }
    }

    private static void Check(int result)
    {
        if (result < 0)
        {
            throw new AudioDeviceException(result);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant value);

    /// <summary><c>PROPERTYKEY</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct PropertyKey(Guid formatId, uint propertyId)
    {
        public readonly Guid FormatId = formatId;
        public readonly uint PropertyId = propertyId;
    }

    /// <summary><c>PROPVARIANT</c>, as far as a string's: its type and its pointer, in its 24 bytes on x64.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PropVariant
    {
        [FieldOffset(0)]
        public ushort Type;

        [FieldOffset(8)]
        public nint Pointer;
    }

    [GeneratedComInterface]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    internal partial interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int Item(uint index, out nint device);
    }

    [GeneratedComInterface]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    internal partial interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetAt(uint index, out PropertyKey key);

        [PreserveSig]
        int GetValue(in PropertyKey key, out PropVariant value);
    }
}

/// <summary>Windows' audio devices can't be listed; the error code alone says why.</summary>
internal sealed class AudioDeviceException : Exception
{
    public AudioDeviceException()
    {
    }

    public AudioDeviceException(string message)
        : base(message)
    {
    }

    public AudioDeviceException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public AudioDeviceException(int error)
        : base(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Listing the audio devices failed with 0x{error:X8}")) => HResult = error;
}
