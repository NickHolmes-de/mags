using System.Globalization;
using Mags.Game;
using Mags.GameData.Extraction;
using Mags.Ledger;
using Mags.Places;
using Mags.Store.Sqlite;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// The universe's file, one SQLite database per channel: <c>universe\&lt;CHANNEL&gt;.db</c> in the app's folder, which
/// the extraction's command writes from the player's own <c>Data.p4k</c> (docs/universe-store.md "The Universe's File").
/// It holds a <c>header</c> of its own, which names its format and the build it came from, and the tables of the
/// <c>universe</c> schema, created from <see cref="StoreTables"/>, so that the file and the store in memory can't drift
/// apart. It is written through a temporary file that then replaces it, and read on a connection given the schema it is
/// in, with <c>trusted_schema</c> off and every table checked as a table, so that nothing a file holds ever runs.
/// </summary>
internal static class UniverseFile
{
    /// <summary>The folder of the files, in the app's folder.</summary>
    public const string FolderName = "universe";

    /// <summary>The format this code writes and reads, which rises with every change to the file's tables or columns.</summary>
    public const int Format = 8;

    /// <summary>The header's table, the file's own and never the store's.</summary>
    public const string HeaderTable = "header";

    private const string Extension = ".db";

    // The name a file is attached by while it is loaded.
    private const string LoadSchema = "file";

    // The header's columns, in the order they are written.
    private const string HeaderCreate = $"CREATE TABLE {HeaderTable} (format INTEGER, channel TEXT, branch TEXT, version TEXT, build TEXT, built_at TEXT)";

    // When it was built, in UTC, as ISO 8601 with every digit .NET keeps, so that it reads back as it was.
    private const string BuiltAtFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    /// <summary>The file's path for <paramref name="channel"/> in the app's folder <paramref name="appFolder"/>.</summary>
    /// <exception cref="ArgumentException">The channel can't name a file.</exception>
    public static string PathFor(string appFolder, string channel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        if (channel.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || channel is "." or "..")
        {
            throw new ArgumentException($"A channel that can't name a file: {channel}", nameof(channel));
        }

        return Path.Combine(appFolder, FolderName, channel.ToUpperInvariant() + Extension);
    }

    /// <summary>
    /// The files in the app's folder <paramref name="appFolder"/>, LIVE's first and then by channel, so that a reader that
    /// takes the first file to know a name takes LIVE's. None when the folder is missing or can't be listed.
    /// </summary>
    public static IReadOnlyList<string> Paths(string appFolder)
    {
        var folder = Path.Combine(appFolder, FolderName);
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.GetFiles(folder, "*" + Extension)
                    .Where(f => Path.GetExtension(f).Equals(Extension, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => Path.GetFileNameWithoutExtension(f).Equals(GameInstall.Live, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether a file of <paramref name="fileBuild"/>, its header's build, is from another build than
    /// <paramref name="gameBuild"/>, the one the game's <c>Game.log</c> named; false while the game's build is not known
    /// (docs/locations.md "Knowing When to Update").
    /// </summary>
    public static bool Stale(string fileBuild, string? gameBuild) => gameBuild is not null && gameBuild != fileBuild;

    /// <summary>
    /// The bytes of the file at <paramref name="path"/>, read whole and shared for read, write and delete, so that an
    /// update can replace the file while it is read; the file is closed once they are read.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="IOException">The file can't be read, as while a scanner holds it.</exception>
    public static byte[] Bytes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    /// Loads a file's <paramref name="bytes"/> into the <c>universe</c> database that <paramref name="writer"/> writes
    /// (docs/universe-store.md "How the App Reads It"): deserialized into a database attached to it for the load, read
    /// (its header, its check and the places' tables), then each table of the schema copied by its named columns into
    /// <c>main</c> in one write transaction, so that a query sees the old tables or the new, never between; then detached,
    /// which frees the copy.
    /// </summary>
    /// <returns>The store of places the file holds.</returns>
    /// <exception cref="InvalidDataException">The file is refused; the tables are left as they were.</exception>
    /// <exception cref="SqliteException">SQLite failed to attach, copy or detach, as when a reader held its lock too
    /// long; the tables are left as they were.</exception>
    public static PlaceStore Load(SqliteConnection writer, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // A copy an earlier load failed to detach goes first, so that one failure never stops every later load.
        Detach(writer);
        writer.Execute($"ATTACH DATABASE ':memory:' AS {LoadSchema}");
        try
        {
            Refusing(() => writer.Deserialize(LoadSchema, bytes));
            var places = Places(writer, LoadSchema);
            Copy(writer, LoadSchema);
            return places;
        }
        finally
        {
            // A failure here leaves the copy for the next load to detach, and never hides the load's own failure.
            Detach(writer);
        }
    }

    /// <summary>Detaches a file attached for a load, if one is; a failure to is left for the next load.</summary>
    private static void Detach(SqliteConnection writer)
    {
        try
        {
            writer.Execute($"DETACH DATABASE {LoadSchema}");
        }
        catch (SqliteException)
        {
            // None attached, or it can't be detached now.
        }
    }

    /// <summary>
    /// Replaces each table of the <c>universe</c> schema in <paramref name="writer"/>'s <c>main</c> with the same table
    /// of <paramref name="schema"/>, by its named columns, each checked as a table with those columns first, in one
    /// transaction that takes the write lock as it begins, as <c>CrewStore.Write</c> does.
    /// </summary>
    private static void Copy(SqliteConnection writer, string schema)
    {
        var tables = StoreTables.All.Where(t => t.Schema == StoreTables.Universe).ToList();
        Refusing(() =>
        {
            foreach (var table in tables)
            {
                RequireTable(writer, schema, table.Name);

                // Prepared, not run, so that a table lacking a column the copy reads refuses the file before the copy begins.
                using var columns = writer.Prepare($"SELECT {string.Join(", ", table.Columns.Select(c => c.Name))} FROM {Quoted(schema)}.{table.Name}");
            }
        });

        writer.Execute("BEGIN IMMEDIATE");
        try
        {
            foreach (var table in tables)
            {
                var columns = string.Join(", ", table.Columns.Select(c => c.Name));
                writer.Execute($"DELETE FROM main.{table.Name}");
                writer.Execute($"INSERT INTO main.{table.Name} ({columns}) SELECT {columns} FROM {Quoted(schema)}.{table.Name}");
            }

            writer.Execute("COMMIT");
        }
        catch
        {
            try
            {
                writer.Execute("ROLLBACK");
            }
            catch (SqliteException)
            {
                // SQLite rolled it back already; the first failure is the one that matters.
            }

            throw;
        }
    }

    /// <summary>
    /// Writes <paramref name="store"/>'s places, <paramref name="ships"/>, <paramref name="items"/>, <paramref name="blueprints"/>, <paramref name="contracts"/> and <paramref name="mining"/> into a new file at <paramref name="path"/>:
    /// first deletes any temporary file a killed update left, then writes the header and every table of the
    /// <c>universe</c> schema in one transaction into a temporary file beside it, with no journal and synced to disk, and
    /// moves it over the old file, so that a crash leaves the old file or the new, never half of either.
    /// </summary>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded; the file stays as it was.</exception>
    /// <exception cref="SqliteException">SQLite refused the file or a row; the file stays as it was.</exception>
    /// <exception cref="IOException">The file can't be written or moved; the file stays as it was.</exception>
    /// <param name="ships">The ships; null for none, which leaves their tables empty.</param>
    /// <param name="items">The items; null for none, which leaves their tables empty.</param>
    /// <param name="blueprints">The blueprints, resources and pools; null for none, which leaves their tables empty.</param>
    /// <param name="contracts">The contracts, factions, standings and areas; null for none, which leaves their tables empty.</param>
    /// <param name="mining">The providers, rocks and refining methods; null for none, which leaves their tables empty.</param>
    public static void Write(string path, PlaceStore store, IEnumerable<ExtractedShip>? ships = null, IEnumerable<ExtractedItem>? items = null, BlueprintsResult? blueprints = null, ContractsResult? contracts = null, MiningResult? mining = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        var rows = PlacesAdapter.Rows(new PlaceIndex(store));
        ShipsAdapter.Add(rows, ships ?? []);
        ItemsAdapter.Add(rows, items ?? []);
        if (blueprints is not null)
        {
            BlueprintsAdapter.Add(rows, blueprints);
        }

        if (contracts is not null)
        {
            ContractsAdapter.Add(rows, contracts);
        }

        if (mining is not null)
        {
            MiningAdapter.Add(rows, mining);
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        DeleteLeftOver(folder, Path.GetFileName(path));
        var temporary = Path.Combine(folder, $"{Path.GetFileName(path)}.{Path.GetRandomFileName()}.tmp");
        try
        {
            using (var connection = SqliteConnection.Open(temporary, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create))
            {
                // A failure deletes the whole file, so no journal is needed; the data is on the disk before the move.
                connection.Execute("PRAGMA journal_mode = OFF");
                connection.Execute("PRAGMA synchronous = FULL");
                connection.Execute("BEGIN");
                connection.Execute(HeaderCreate);
                using (var header = connection.Prepare($"INSERT INTO {HeaderTable} VALUES (?, ?, ?, ?, ?, ?)"))
                {
                    Bind(header, Format, store.Channel, store.Branch, store.Version, store.Build,
                        store.BuiltAt.UtcDateTime.ToString(BuiltAtFormat, CultureInfo.InvariantCulture));
                    header.Step();
                }

                foreach (var table in rows.Tables)
                {
                    connection.Execute(table.Create);
                    using var insert = connection.Prepare(table.Insert);
                    foreach (var row in rows.Of(table))
                    {
                        Bind(insert, row);
                        insert.Step();
                        insert.Reset();
                    }
                }

                connection.Execute("COMMIT");
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// The header of the file at <paramref name="path"/>, the reader's first step alone: the file's bytes read whole,
    /// shared with an update that replaces it, into a database in memory, and no table but the header read.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="InvalidDataException">The file is refused, as <see cref="Header(SqliteConnection, string)"/> says.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static UniverseHeader ReadHeader(string path) => OnCopy(Bytes(path), Header);

    /// <summary>The store of places the file at <paramref name="path"/> holds, read as <see cref="Places(SqliteConnection, string)"/> says.</summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="InvalidDataException">The file is refused.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static PlaceStore Read(string path) => OnCopy(Bytes(path), Places);

    /// <summary>The store of places a file's <paramref name="bytes"/> hold, read on a connection of its own in memory.</summary>
    /// <exception cref="InvalidDataException">The file is refused.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static PlaceStore Read(byte[] bytes) => OnCopy(bytes, Places);

    /// <summary>
    /// The channel of the file at <paramref name="path"/> and its contracts, each with its ID, its definition's name and
    /// its faction's name, for a contract run's faction (docs/ledger-runs.md "A Contract's Faction"): the header read first, then <c>contracts</c> and
    /// <c>factions</c>, each checked as a table. A contract with no ID or name is left out.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="InvalidDataException">The file is refused.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static (string Channel, IReadOnlyList<StoreContract> Contracts) ReadContracts(string path) => OnCopy(Bytes(path), (connection, schema) =>
    {
        var header = Header(connection, schema);
        return Refusing(() =>
        {
            RequireTable(connection, schema, StoreTables.Contracts.Name);
            RequireTable(connection, schema, StoreTables.Factions.Name);
            var contracts = new List<StoreContract>();
            using var read = connection.Prepare(
                $"SELECT c.id, c.name, f.name FROM {Quoted(schema)}.{StoreTables.Contracts.Name} c " +
                $"LEFT JOIN {Quoted(schema)}.{StoreTables.Factions.Name} f ON f.faction = c.faction");
            while (read.Step())
            {
                if (read.GetText(0) is { } id && read.GetText(1) is { } name)
                {
                    contracts.Add(new StoreContract(id, name, read.GetText(2)));
                }
            }

            return ((string Channel, IReadOnlyList<StoreContract> Contracts))(header.Channel, contracts);
        });
    });

    /// <summary>
    /// The stock ships of the file at <paramref name="path"/>, each by its name as the ledger speaks it and its maker,
    /// for <c>voice measure-names</c> (docs/voice-listening.md "Measuring the Names Heard"): the header read first, then
    /// <c>ships</c>, checked as a table. A ship with no name is left out.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no file.</exception>
    /// <exception cref="InvalidDataException">The file is refused.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    public static IReadOnlyList<UniverseShip> ReadShips(string path) => OnCopy(Bytes(path), (connection, schema) =>
    {
        Header(connection, schema);
        return Refusing(() =>
        {
            RequireTable(connection, schema, StoreTables.Ships.Name);
            var ships = new List<UniverseShip>();
            using var read = connection.Prepare(
                $"SELECT ship, manufacturer FROM {Quoted(schema)}.{StoreTables.Ships.Name} WHERE stock = '{StoreTables.Yes}'");
            while (read.Step())
            {
                if (read.GetText(0) is { } ship)
                {
                    ships.Add(new UniverseShip(ship, read.GetText(1)));
                }
            }

            return (IReadOnlyList<UniverseShip>)ships;
        });
    });

    /// <summary>
    /// The header of the file in <paramref name="schema"/> on <paramref name="connection"/>: <c>header</c> checked as a
    /// table, then its format read alone, then its other fields. Nothing else of the file is read.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not SQLite, has no header, a header that is no table or has no
    /// row, or is of another format; the message names SQLite's extended error code alone, never the file's content.</exception>
    public static UniverseHeader Header(SqliteConnection connection, string schema) => Refusing(() =>
    {
        ArgumentNullException.ThrowIfNull(connection);
        connection.Execute("PRAGMA trusted_schema = OFF");
        RequireTable(connection, schema, HeaderTable);
        using (var format = connection.Prepare($"SELECT format FROM {Quoted(schema)}.{HeaderTable}"))
        {
            if (!format.Step())
            {
                throw new InvalidDataException("A universe's file whose header has no row");
            }

            if (format.Kind(0) != SqliteValueKind.WholeNumber || format.GetInt64(0) != Format)
            {
                throw new InvalidDataException(format.Kind(0) == SqliteValueKind.WholeNumber
                    ? $"A universe's file of format {format.GetInt64(0)}; the app reads format {Format}"
                    : $"A universe's file with no format; the app reads format {Format}");
            }

            if (format.Step())
            {
                throw new InvalidDataException("A universe's file whose header has more than one row");
            }
        }

        using var fields = connection.Prepare($"SELECT channel, branch, version, build, built_at FROM {Quoted(schema)}.{HeaderTable}");
        fields.Step();
        return new UniverseHeader(
            Format,
            fields.GetText(0) ?? string.Empty,
            fields.GetText(1) ?? string.Empty,
            fields.GetText(2) ?? string.Empty,
            fields.GetText(3) ?? string.Empty,
            DateTimeOffset.TryParseExact(fields.GetText(4), BuiltAtFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var built)
                ? built
                : throw new InvalidDataException("A universe's file whose header has no time it was built"));
    });

    /// <summary>
    /// The store of places the file in <paramref name="schema"/> on <paramref name="connection"/> holds: its header
    /// first, as <see cref="Header(SqliteConnection, string)"/> reads it, then <c>PRAGMA quick_check</c>, then each of the
    /// places' tables, checked as a table and read by its named columns. The file's other tables are not read here.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is refused: as the header refuses it, or it fails the check, or a
    /// table is missing, is no table, or lacks a column the app reads.</exception>
    public static PlaceStore Places(SqliteConnection connection, string schema)
    {
        var header = Header(connection, schema);
        return Refusing(() =>
        {
            using (var check = connection.Prepare($"PRAGMA {Quoted(schema)}.quick_check"))
            {
                if (!check.Step() || check.GetText(0) != "ok" || check.Step())
                {
                    throw new InvalidDataException("A universe's file that fails SQLite's check");
                }
            }

            var rows = new StoreRows(StoreTables.Universe);
            foreach (var table in PlacesAdapter.Tables)
            {
                RequireTable(connection, schema, table.Name);
                using var read = connection.Prepare($"SELECT {string.Join(", ", table.Columns.Select(c => c.Name))} FROM {Quoted(schema)}.{table.Name}");
                while (read.Step())
                {
                    var row = new object?[table.Columns.Count];
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = read.Kind(i) switch
                        {
                            SqliteValueKind.WholeNumber => read.GetInt64(i),
                            SqliteValueKind.Real => read.GetDouble(i),
                            SqliteValueKind.Text => read.GetText(i),
                            SqliteValueKind.Null => null,
                            _ => throw new InvalidDataException($"A universe's file whose {table.Name} holds a blob"),
                        };
                    }

                    rows.Add(table, row);
                }
            }

            return PlacesAdapter.Store(header, rows);
        });
    }

    /// <summary>
    /// Deserializes a file's <paramref name="bytes"/> into a database in memory on a connection of its own, and runs
    /// <paramref name="read"/> on its <c>main</c>.
    /// </summary>
    private static T OnCopy<T>(byte[] bytes, Func<SqliteConnection, string, T> read)
    {
        using var connection = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create);
        Refusing(() => connection.Deserialize(bytes));
        return read(connection, "main");
    }

    /// <summary>Refuses unless <paramref name="name"/> is a table in <paramref name="schema"/>, so that a view or trigger a file holds never runs.</summary>
    private static void RequireTable(SqliteConnection connection, string schema, string name)
    {
        using var type = connection.Prepare($"SELECT type FROM {Quoted(schema)}.sqlite_schema WHERE name = ?");
        type.Bind(1, name);
        if (!type.Step())
        {
            throw new InvalidDataException($"A universe's file with no {name}");
        }

        if (type.GetText(0) != "table")
        {
            throw new InvalidDataException($"A universe's file whose {name} is no table");
        }
    }

    /// <summary>Runs <paramref name="read"/>, turning SQLite's failure into a refusal that names its extended error code alone.</summary>
    private static T Refusing<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (SqliteException e)
        {
            throw new InvalidDataException($"A universe's file SQLite can't read (error {e.ResultCode})", e);
        }
    }

    private static void Refusing(Action read) => Refusing(() =>
    {
        read();
        return 0;
    });

    // A schema's name as SQL takes it: only the app's own names, of letters, digits and underscores, are ever given.
    private static string Quoted(string schema) =>
        schema.Length > 0 && schema.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            ? $"\"{schema}\""
            : throw new ArgumentException($"A schema that is no name: {schema}", nameof(schema));

    private static void Bind(SqliteStatement statement, params object?[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            statement.Bind(i + 1, values[i]);
        }
    }

    /// <summary>Deletes the temporary files a killed update of <paramref name="file"/> left, so that none piles up; one in use is left.</summary>
    private static void DeleteLeftOver(string folder, string file)
    {
        foreach (var left in Directory.GetFiles(folder, $"{file}.*.tmp"))
        {
            try
            {
                File.Delete(left);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another update's, still being written: it deletes its own.
            }
        }
    }
}

/// <summary>The universe's file's header (docs/universe-store.md "Its Header").</summary>
/// <param name="Format">The file's format, <see cref="UniverseFile.Format"/>.</param>
/// <param name="Channel">The channel it was built for, such as <c>LIVE</c>.</param>
/// <param name="Branch">The game's branch, such as <c>sc-alpha-4.10.0</c>.</param>
/// <param name="Version">The game's version, such as <c>4.10.201.48085</c>.</param>
/// <param name="Build">The build, <c>build_manifest.id</c>'s <c>RequestedP4ChangeNum</c>, which <c>Game.log</c> names.</param>
/// <param name="BuiltAt">When the file was built.</param>
internal sealed record UniverseHeader(int Format, string Channel, string Branch, string Version, string Build, DateTimeOffset BuiltAt);

/// <summary>A stock ship of the universe's file: its name as the ledger speaks it (<c>ships.ship</c>) and its maker, null where it has none.</summary>
internal sealed record UniverseShip(string Ship, string? Manufacturer);
