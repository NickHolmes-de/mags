using Mags.Voice.Recognition;

namespace Mags.VoiceFiles;

/// <summary>What the downloads fetch: the speech model.</summary>
internal sealed record SetupFiles(PinnedDownload Model)
{
    /// <summary>The files the code pins (<see cref="SpeechFiles"/>).</summary>
    public static SetupFiles Pinned { get; } = new(SpeechFiles.ModelDownload);
}

/// <summary>
/// Voice's downloads, as both <c>mags setup</c> and the settings window's Voice Files page run them (docs/voice.md "Setting Voice Up", ADR 0052,
/// CLOUD-12): whether the speech model is missing or fails its check, fetched through <see cref="ModelDownloader"/>
/// and moved into place. It is kept only once it matches its pin, and every temporary file is deleted, as a crash's
/// are at the next run.
/// </summary>
internal sealed class VoiceDownloads(SetupFiles files, string folder, ModelDownloader downloader)
{
    /// <summary>The file held open while one run fetches, so that <c>mags setup</c> and the app never fetch at once.</summary>
    public const string HoldName = "voice-downloads.lock";

    /// <summary>What is fetched.</summary>
    public SetupFiles Files => files;

    private string ModelPath => Path.Combine(folder, files.Model.File.Name);

    /// <summary>
    /// The downloads needed: the speech model when it is missing or fails its check. The file is read whole to check
    /// it, so this is never called on the dispatcher.
    /// </summary>
    public IReadOnlyList<PinnedDownload> Missing() => Passes(files.Model.File, ModelPath) ? [] : [files.Model];

    /// <summary>Each model file, and whether it is in place and passes its check.</summary>
    public IReadOnlyList<(PinnedFile File, bool InPlace)> InPlace() => [(files.Model.File, Passes(files.Model.File, ModelPath))];

    /// <summary>
    /// Fetches <paramref name="download"/> into a temporary file in the app's folder, reporting the bytes written; the
    /// checked temporary file is in the result's path, for <see cref="KeepModel"/>.
    /// </summary>
    public Task<Download> FetchAsync(PinnedDownload download, Action<long> progress, CancellationToken cancellation) =>
        downloader.FetchAsync(download, folder, progress, cancellation);

    /// <summary>
    /// Moves the checked speech model into place, replacing one that failed its check; the failure's type when it
    /// could not be, when the temporary file is deleted.
    /// </summary>
    public string? KeepModel(string checkedFile)
    {
        try
        {
            File.Move(checkedFile, ModelPath, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ModelDownloader.Delete(checkedFile);
            return e.GetType().Name;
        }
    }

    /// <summary>
    /// Holds the app's folder's downloads for one run, so that <c>mags setup</c> and the settings window's downloads
    /// never clear or replace each other's files; null when another run holds them. The file is deleted as it is let
    /// go, and one a crash left is taken again, since Windows closes it with the process.
    /// </summary>
    public IDisposable? Hold()
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, HoldName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Clears downloads a crash or a kill left behind; called only while held.</summary>
    public void ClearUnfinished()
    {
        Directory.CreateDirectory(folder);
        foreach (var part in Directory.EnumerateFiles(folder, "*" + ModelDownloader.PartExtension))
        {
            ModelDownloader.Delete(part);
        }
    }

    /// <summary>Whether the file is there and matches its pin; one that can't be read does not.</summary>
    private static bool Passes(PinnedFile file, string path)
    {
        try
        {
            return File.Exists(path) && SpeechFiles.Matches(file, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
