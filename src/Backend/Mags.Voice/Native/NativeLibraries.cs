using System.Runtime.InteropServices;

namespace Mags.Voice.Native;

/// <summary>
/// The native libraries voice calls, <c>whisper.cpp</c>'s, loaded by their full paths once their pins are checked, with
/// this assembly's <c>LibraryImport</c> calls bound to those handles, so that no other copy on the search path is ever
/// called (ADR 0013). One resolver serves them all, since an assembly has one.
/// </summary>
internal static class NativeLibraries
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, nint> Handles = new(StringComparer.Ordinal);
    private static bool _resolving;

    /// <summary>
    /// Loads each library not loaded yet from <paramref name="folder"/>, in the order given, so that each one's imports
    /// find those loaded before. The libraries stay loaded for the process's life, as Windows keeps them.
    /// </summary>
    public static void Load(string folder, params string[] names)
    {
        lock (Gate)
        {
            foreach (var name in names)
            {
                if (!Handles.ContainsKey(name))
                {
                    Handles[name] = NativeLibrary.Load(Path.Combine(folder, name + ".dll"));
                }
            }

            if (_resolving)
            {
                return;
            }

            // Every other import of the assembly (Raw Input, the HID parser, WASAPI) is left to the default search.
            NativeLibrary.SetDllImportResolver(typeof(NativeLibraries).Assembly, (name, _, _) =>
            {
                lock (Gate)
                {
                    return Handles.GetValueOrDefault(name);
                }
            });
            _resolving = true;
        }
    }
}
