using Mags.Places;
using Mags.Store.Sqlite;
using Mags.Voice.Phrases;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// The universe's names the speech model's prompt adds after the app's own (docs/voice-commands.md "Matching"), from
/// every channel's universe's file in the app's folder: its stock ships by name, and its planets, moons, cities and
/// stations the starmap shows, in that order. <c>voice measure-names</c> gathers its universe candidate here too, so
/// that the app and the measure build the same prompt. A file that is missing, refused or unreadable gives no name, and
/// with no SQLite no file does, so that the prompt is then <see cref="PhraseTable.Prompt"/>.
/// </summary>
/// <param name="appFolder">The app's folder, which holds the <c>universe</c> folder.</param>
internal sealed class PromptNameFiles(string appFolder)
{
    private static readonly PlaceKind[] SaidKinds = [PlaceKind.Planet, PlaceKind.Moon, PlaceKind.City, PlaceKind.Station];

    private readonly Lock _gate = new();

    // The files' stamps the names were last read from whole, so that they are read again only when one changes, and the
    // names of that read.
    private (string Path, FileStamp Stamp)[]? _files;
    private PromptNames? _whole;

    /// <summary>
    /// The names of every file now, read again only when a file has been added, changed or removed, and whether every
    /// file was read. When one failed, as under a passing lock just after a write, the names of the last whole read are
    /// given in their place, so that a moment's failure takes no name away; with none yet, those of the files that read.
    /// Not whole, the files are read again at the next call.
    /// </summary>
    public (PromptNames Names, bool Whole) Current()
    {
        var paths = UniverseFile.Paths(appFolder);
        var files = paths.Select(path => (path, FileStamp.Of(path))).ToArray();
        lock (_gate)
        {
            if (_files is { } read && _whole is { } whole && read.SequenceEqual(files))
            {
                return (whole, true);
            }
        }

        var (ships, stores, failures) = ReadFiles(paths);
        var names = new PromptNames(Places(stores), Ships(ships));
        lock (_gate)
        {
            if (failures.Count > 0)
            {
                _files = null;
                return (_whole ?? names, false);
            }

            (_files, _whole) = (files, names);
            return (names, true);
        }
    }

    /// <summary>
    /// The stock ships and the stores of places of the files at <paramref name="paths"/>, in their order, each read once
    /// and closed, and the type of each failure, which names no place; none when every file was read.
    /// </summary>
    public static (List<UniverseShip> Ships, List<PlaceStore> Stores, List<string> Failures) ReadFiles(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var ships = new List<UniverseShip>();
        var stores = new List<PlaceStore>();
        var failures = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                var fileShips = UniverseFile.ReadShips(path);
                stores.Add(UniverseFile.Read(path));
                ships.AddRange(fileShips);
            }
            catch (SqliteLoadException e)
            {
                // No SQLite: no file can be read.
                failures.Add(e.GetType().Name);
                break;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or SqliteException)
            {
                failures.Add(e.GetType().Name);
            }
        }

        return (ships, stores, failures);
    }

    /// <summary>The stock ships, by name, each once, with case ignored.</summary>
    public static List<string> Ships(IEnumerable<UniverseShip> ships)
    {
        ArgumentNullException.ThrowIfNull(ships);
        return Distinct(ships.Select(s => SpokenText.Name(s.Ship)).Order(StringComparer.Ordinal));
    }

    /// <summary>The planets, moons, cities and stations the starmap shows, in that order, each by name and once.</summary>
    public static List<string> Places(IEnumerable<PlaceStore> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);
        return Distinct(stores
            .SelectMany(s => s.Places)
            .Where(p => p.Shown && SaidKinds.Contains(p.Kind))
            .OrderBy(p => Array.IndexOf(SaidKinds, p.Kind))
            .ThenBy(p => SpokenText.Name(p.Name), StringComparer.Ordinal)
            .Select(p => SpokenText.Name(p.Name)));
    }

    private static List<string> Distinct(IEnumerable<string> names) =>
        [.. names.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
}
