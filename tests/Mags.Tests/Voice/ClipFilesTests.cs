using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class ClipFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Writes every clip of the table into <paramref name="folder"/>, each a short made-up wave, with its line in
    /// <c>clips.txt</c>, as a player's folder holds them from before the clips stopped being made.
    /// </summary>
    internal static void PlaceAll(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var clip in ClipTable.All)
        {
            ClipFiles.WriteWave(Path.Combine(folder, clip.Name + ".wav"), [0.1f, 0.2f, 0.1f]);
        }

        File.WriteAllLines(Path.Combine(folder, ClipFiles.ListName), ClipTable.All.Select(ClipFiles.Line));
    }

    [Fact]
    public void Stale_EveryClipPlaced_IsEmpty()
    {
        var files = new ClipFiles(_folder);
        Assert.Equal(ClipTable.All.Count, files.Stale().Count);

        PlaceAll(_folder);

        Assert.Empty(files.Stale());
    }

    [Fact]
    public void Stale_AClipWhoseLineDiffers_IsStale()
    {
        PlaceAll(_folder);
        var list = Path.Combine(_folder, ClipFiles.ListName);
        File.WriteAllLines(list, File.ReadAllLines(list).Select(l => l.StartsWith("too_long\t", StringComparison.Ordinal) ? "too_long\tchanged\tvoice\tmodel" : l));

        Assert.Equal(["too_long"], new ClipFiles(_folder).Stale().Select(c => c.Name));
    }

    [Fact]
    public void Stale_AClipWhoseFileIsMissing_IsStale()
    {
        PlaceAll(_folder);
        File.Delete(Path.Combine(_folder, "say_again.wav"));

        Assert.Equal(["say_again"], new ClipFiles(_folder).Stale().Select(c => c.Name));
    }

    [Fact]
    public void Load_ReadsTheSamplesWritten_AndNullForAMissingClip()
    {
        Directory.CreateDirectory(_folder);
        ClipFiles.WriteWave(Path.Combine(_folder, "cancelled.wav"), [0f, 0.5f, -0.5f, 1f]);
        var files = new ClipFiles(_folder);

        var samples = files.Load("cancelled");

        Assert.NotNull(samples);
        Assert.Equal([0f, 0.5f, -0.5f, 1f], samples.Select(s => MathF.Round(s, 3)));
        Assert.Null(files.Load("say_again"));
    }

    [Fact]
    public void ReadWave_RefusesAnotherFormat()
    {
        var path = Path.Combine(_folder, "x.wav");
        Directory.CreateDirectory(_folder);
        ClipFiles.WriteWave(path, [0.1f]);
        var bytes = File.ReadAllBytes(path);
        bytes[24] = 0x44; // 44,100 Hz's low byte, so that the rate is not the clips'

        Assert.Null(ClipFiles.ReadWave(bytes));
        Assert.Null(ClipFiles.ReadWave("not a wave"u8));
    }
}
