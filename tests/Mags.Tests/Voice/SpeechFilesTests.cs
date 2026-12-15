using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Mags.Voice;
using Mags.Voice.Native;
using Mags.Voice.Recognition;

namespace Mags.Tests.Voice;

public sealed class SpeechFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Pins_AreEachASha256AndNameEachFileOnce()
    {
        var pins = SpeechFiles.Libraries.Append(SpeechFiles.Model).ToList();

        Assert.All(pins, p => Assert.Matches("^[0-9a-f]{64}$", p.Sha256));
        Assert.Equal(pins.Count, pins.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(SpeechFiles.Libraries, p => p.Name == "whisper.dll");
        Assert.Contains(SpeechFiles.Libraries, p => p.Name == "ggml-base.dll");
    }

    [Fact]
    public void Check_ADllMissing_IsTheLibraryMissing()
    {
        var e = Assert.Throws<SpeechLoadException>(() => SpeechFiles.Check(_folder, Path.Combine(_folder, "model.bin")));

        Assert.IsType<SpeechLibraryMissing>(e.Problem.Value);
        Assert.Equal("whisper.dll is missing", e.Message);
    }

    [Fact]
    public void Check_ADllChanged_FailsItsCheck()
    {
        foreach (var library in SpeechFiles.Libraries)
        {
            File.WriteAllText(Path.Combine(_folder, library.Name), "not the pinned file");
        }

        var e = Assert.Throws<SpeechLoadException>(() => SpeechFiles.Check(_folder, Path.Combine(_folder, "model.bin")));

        Assert.IsType<SpeechFileFailedCheck>(e.Problem.Value);
        Assert.Equal("whisper.dll is not the file pinned", e.Message);
        Assert.DoesNotContain(_folder, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ClipBuffer_Clear_ZeroesTheSamplesTheClipHeld()
    {
        var buffer = new Mags.Voice.Audio.ClipBuffer();
        buffer.Append([1_000, -2_000, 3_000]);
        var clip = buffer.Clip;

        buffer.Clear();

        Assert.Equal(0, buffer.Count);
        Assert.All(clip.ToArray(), s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Matches_TheFilesHash_IsTrue()
    {
        var path = Path.Combine(_folder, "a.bin");
        File.WriteAllText(path, "made up");
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("made up")));

        Assert.True(SpeechFiles.Matches(new PinnedFile("a.bin", hash), path));
        Assert.False(SpeechFiles.Matches(new PinnedFile("a.bin", new string('0', 64)), path));
    }

    [Fact]
    public void FullParams_HasTheLayoutOfRelease_b5907()
    {
        // whisper.h of b5907 on x64: the struct is passed by value, so every offset must be the C compiler's.
        Assert.Equal(304, Marshal.SizeOf<WhisperMethods.FullParams>());
        Assert.Equal(4, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.NThreads)));
        Assert.Equal(20, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.Translate)));
        Assert.Equal(27, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.PrintTimestamps)));
        Assert.Equal(52, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.DebugMode)));
        Assert.Equal(56, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.AudioCtx)));
        Assert.Equal(72, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.InitialPrompt)));
        Assert.Equal(104, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.Language)));
        Assert.Equal(112, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.DetectLanguage)));
        Assert.Equal(160, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.NewSegmentCallback)));
        Assert.Equal(264, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.GrammarPenalty)));
        Assert.Equal(272, (int)Marshal.OffsetOf<WhisperMethods.FullParams>(nameof(WhisperMethods.FullParams.VadModelPath)));
        Assert.Equal(48, Marshal.SizeOf<WhisperMethods.ContextParams>());
        Assert.Equal(24, (int)Marshal.OffsetOf<WhisperMethods.ContextParams>(nameof(WhisperMethods.ContextParams.DtwAheadsCount)));
    }
}
