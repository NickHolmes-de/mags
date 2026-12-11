using System.Text.Json;
using System.Text.Json.Serialization;
using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// Mags's notes on the player, <c>notes.json</c> in the app's folder (docs/crew-member-store.md "Mags's Notes",
/// DATA-32): read for the briefing of every exchange, written by <c>keep_note</c>, and listed and erased by
/// <c>mags notes</c>. The file is the notes' one truth, so that an erase by the console command, a process of its own,
/// is the background app's at its next exchange: each read checks the file's length and last write, and reads it again
/// only when they have changed. Each change reads the file again and rewrites it whole, through a temporary file that
/// then replaces it, so that an erased note is gone from the file, and a crash leaves the old notes or the new, never
/// half; and under <c>notes.json.lock</c>, opened by one process at a time, so that a change the other process made
/// meanwhile is kept. Only the notes that keep <see cref="NoteRules"/> are read, the first ten, so that a note edited
/// by hand is never sent as one Mags could not have kept. A file that is not notes is left as it is, unread and unwritten,
/// until it is erased. Every failure is logged by its exception's type alone, never a note (DATA-5, DATA-6).
/// </summary>
/// <param name="wait">How a change waits for the lock between tries: <see cref="Thread.Sleep(TimeSpan)"/> unless a test gives its own.</param>
internal sealed class NotesFile(string path, AppLog log, Action<TimeSpan>? wait = null) : IMagsNotes
{
    /// <summary>The notes' file name in the app's folder.</summary>
    public const string FileName = "notes.json";

    /// <summary>How many times a change tries for the lock, <see cref="LockWait"/> apart, before it gives up.</summary>
    private const int LockTries = 20;

    private static readonly TimeSpan LockWait = TimeSpan.FromMilliseconds(50);

    private readonly Action<TimeSpan> _wait = wait ?? Thread.Sleep;
    private readonly Lock _gate = new();

    // The notes as last read, and the file's stamp then; read and written under the gate.
    private IReadOnlyList<string> _notes = [];
    private FileStamp? _readAt;

    public IReadOnlyList<string> Read()
    {
        lock (_gate)
        {
            var stamp = FileStamp.Of(path);
            if (_readAt == stamp)
            {
                return _notes;
            }

            var (notes, read) = Load();
            if (read != Loaded.Failed)
            {
                // Read, or not notes: either is kept until the file changes, so that a file not notes is logged once.
                (_notes, _readAt) = (notes, stamp);
            }

            return _notes;
        }
    }

    public NoteOutcome Keep(string note, int? replaces)
    {
        ArgumentNullException.ThrowIfNull(note);
        NoteOutcome? outcome = null;
        var changed = Change(notes =>
        {
            if (replaces is { } index)
            {
                if (index < 0 || index >= notes.Count)
                {
                    outcome = NoteOutcome.NoSuchNote;
                    return null;
                }

                notes[index] = note;
                outcome = NoteOutcome.Replaced;
                return notes;
            }

            if (notes.Count >= NoteRules.MostNotes)
            {
                outcome = NoteOutcome.Full;
                return null;
            }

            notes.Add(note);
            outcome = NoteOutcome.Kept;
            return notes;
        });

        return changed ? outcome!.Value : outcome is NoteOutcome.NoSuchNote or NoteOutcome.Full ? outcome.Value : NoteOutcome.NotWritten;
    }

    /// <summary>
    /// Erases the note at <paramref name="index"/>, counted from 0 as the notes are read, and only while it reads
    /// <paramref name="expected"/> when that is given, so that a list since changed erases nothing it did not show: true
    /// when it is erased, false when there is none there or it reads otherwise, and null when the file can't be read or
    /// written.
    /// </summary>
    public bool? Erase(int index, string? expected = null)
    {
        var found = true;
        var changed = Change(notes =>
        {
            if (index < 0 || index >= notes.Count || (expected is not null && notes[index] != expected))
            {
                found = false;
                return null;
            }

            notes.RemoveAt(index);
            return notes;
        });

        return changed ? true : found ? null : false;
    }

    /// <summary>
    /// Erases every note by deleting the file, a file that is not notes included; false when it can't be deleted.
    /// </summary>
    public bool EraseAll()
    {
        using var held = Hold();
        if (held is null)
        {
            return false;
        }

        try
        {
            File.Delete(path);
            File.Delete(path + ".tmp");
            lock (_gate)
            {
                (_notes, _readAt) = ([], null);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Mags's notes can't be erased: {e.GetType().Name}");
            return false;
        }
    }

    /// <summary>
    /// Under the lock, reads the notes again, hands them to <paramref name="change"/>, and writes what it gives back;
    /// null from it writes nothing. False when nothing was written: the change gave null, or the file couldn't be held,
    /// read as notes, or written.
    /// </summary>
    private bool Change(Func<List<string>, List<string>?> change)
    {
        using var held = Hold();
        if (held is null)
        {
            return false;
        }

        var (notes, read) = Load();
        if (read != Loaded.Read)
        {
            return false;
        }

        if (change([.. notes]) is not { } changed)
        {
            return false;
        }

        var temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, new NotesDocument(changed), NotesJson.Default.NotesDocument);
                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Mags's notes can't be written: {e.GetType().Name}");
            return false;
        }

        lock (_gate)
        {
            (_notes, _readAt) = (NoteRules.Sendable(changed), FileStamp.Of(path));
        }

        return true;
    }

    /// <summary>How a read of the file went.</summary>
    private enum Loaded
    {
        /// <summary>Read, or missing, which is no notes.</summary>
        Read,

        /// <summary>Read, but not notes: left as it is.</summary>
        NotNotes,

        /// <summary>Not read for now, as while another program holds it.</summary>
        Failed,
    }

    /// <summary>The notes in the file that keep <see cref="NoteRules"/>, the first ten; none when it is missing or not notes.</summary>
    private (IReadOnlyList<string> Notes, Loaded Read) Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return ([], Loaded.Read);
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var document = JsonSerializer.Deserialize(stream, NotesJson.Default.NotesDocument);
            return document?.Notes is { } notes ? (NoteRules.Sendable(notes.OfType<string>()), Loaded.Read) : ([], Loaded.NotNotes);
        }
        catch (JsonException e)
        {
            log.Warning($"Mags's notes are not notes, so none is read and none is kept until they are erased: {e.GetType().Name}");
            return ([], Loaded.NotNotes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Mags's notes can't be read: {e.GetType().Name}");
            return ([], Loaded.Failed);
        }
    }

    /// <summary>
    /// The lock file, held open by this process alone, tried <see cref="LockTries"/> times; null, logged, when another
    /// process holds it throughout, or it can't be made.
    /// </summary>
    private FileStream? Hold()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < LockTries)
            {
                _wait(LockWait);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Warning($"Mags's notes can't be held for a change: {e.GetType().Name}");
                return null;
            }
        }
    }
}

/// <summary>The notes' file: the notes, oldest first, each Mags's own words, and nothing else.</summary>
internal sealed record NotesDocument(IReadOnlyList<string?>? Notes);

/// <summary>The source-generated JSON context of the notes' file.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true)]
[JsonSerializable(typeof(NotesDocument))]
internal sealed partial class NotesJson : JsonSerializerContext;
