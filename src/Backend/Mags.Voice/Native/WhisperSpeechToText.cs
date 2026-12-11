using System.Runtime.InteropServices;
using System.Text;
using Mags.Voice.Phrases;
using Mags.Voice.Recognition;

namespace Mags.Voice.Native;

/// <summary>
/// <c>whisper.cpp</c> on the CPU, as ADR 0013 decides: four threads, the encoder's context cut to 15 seconds
/// (<c>audio_ctx</c> 750), English, and a prompt of the phrases and the game's names, <see cref="PhraseTable.Prompt"/>
/// until <see cref="UsePrompt"/> gives the one built from the universe's names. Nothing it says reaches a file,
/// the console or the log: its printing is off, and its log and ggml's go to a callback that drops every line, so that
/// no token of what was said is written anywhere (DATA-19).
/// </summary>
/// <remarks>Not thread-safe: <see cref="Recogniser"/> hands it one clip at a time.</remarks>
internal sealed class WhisperSpeechToText : ISpeechToText, ISpeechTrial
{
    /// <summary>The encoder's context for 15 seconds of audio, the longest clip (DATA-14).</summary>
    public const int AudioContext = 750;

    /// <summary>The threads, on the CPU only, so that the GPU is left to the game.</summary>
    public static readonly int Threads = Math.Min(4, Environment.ProcessorCount);

    // Kept for the process's life, since the libraries keep the pointer once it is set.
    private static readonly WhisperMethods.LogCallback DropLine = (_, _, _) => { };

    private nint _context;

    // Replaced between clips only, by UsePrompt, so that a clip is never heard under a prompt being freed.
    private nint _prompt;
    private readonly nint _language;

    private WhisperSpeechToText(nint context)
    {
        _context = context;
        _prompt = Marshal.StringToCoTaskMemUTF8(PhraseTable.Prompt);
        _language = Marshal.StringToCoTaskMemUTF8("en");
    }

    /// <summary>
    /// Silences the libraries' logs, registers ggml's CPU variant from <paramref name="libraryFolder"/> once in the
    /// process, and loads the model; the files must have passed their check.
    /// </summary>
    /// <exception cref="SpeechLoadException">No CPU variant registered, or the model failed to load.</exception>
    public static WhisperSpeechToText Load(string libraryFolder, string modelPath)
    {
        var drop = Marshal.GetFunctionPointerForDelegate(DropLine);
        WhisperMethods.GgmlLogSet(drop, 0);
        WhisperMethods.WhisperLogSet(drop, 0);

        // Loaded once: a second load, as after a failure, finds the variant registered already.
        if (WhisperMethods.BackendDeviceCount() == 0)
        {
            WhisperMethods.BackendLoadAllFromPath(libraryFolder);
            if (WhisperMethods.BackendDeviceCount() == 0)
            {
                throw new SpeechLoadException(new SpeechModelFailed(), "no ggml CPU variant could be loaded");
            }
        }

        var parameters = WhisperMethods.ContextDefaultParams();
        parameters.UseGpu = 0;
        parameters.FlashAttn = 0;
        var context = WhisperMethods.InitFromFile(modelPath, parameters);
        return context == 0
            ? throw new SpeechLoadException(new SpeechModelFailed(), "the model failed to load")
            : new WhisperSpeechToText(context);
    }

    public string Transcribe(ReadOnlySpan<float> samples) => Transcribe(samples, _prompt);

    public void UsePrompt(string prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ObjectDisposedException.ThrowIf(_context == 0, this);
        var old = _prompt;
        _prompt = Marshal.StringToCoTaskMemUTF8(prompt);
        Marshal.FreeCoTaskMem(old);
    }

    /// <summary>Half the model's text context, the most of a prompt <c>whisper_full</c> keeps.</summary>
    public int PromptLimit
    {
        get
        {
            ObjectDisposedException.ThrowIf(_context == 0, this);
            return WhisperMethods.TextContext(_context) / 2;
        }
    }

    public int Tokens(string prompt)
    {
        ObjectDisposedException.ThrowIf(_context == 0, this);
        Span<int> tokens = new int[1024];
        var count = WhisperMethods.Tokenize(_context, prompt, tokens, tokens.Length);
        return Math.Abs(count);
    }

    public string Transcribe(ReadOnlySpan<float> samples, string prompt)
    {
        var text = Marshal.StringToCoTaskMemUTF8(prompt);
        try
        {
            return Transcribe(samples, text);
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    private string Transcribe(ReadOnlySpan<float> samples, nint prompt)
    {
        ObjectDisposedException.ThrowIf(_context == 0, this);
        var parameters = WhisperMethods.FullDefaultParams(WhisperMethods.SamplingGreedy);
        parameters.NThreads = Threads;
        parameters.AudioCtx = AudioContext;
        parameters.InitialPrompt = prompt;
        parameters.Language = _language;
        parameters.DetectLanguage = 0;
        parameters.Translate = 0;
        parameters.NoContext = 1;
        parameters.NoTimestamps = 1;
        parameters.SingleSegment = 1;
        parameters.PrintSpecial = 0;
        parameters.PrintProgress = 0;
        parameters.PrintRealtime = 0;
        parameters.PrintTimestamps = 0;
        parameters.DebugMode = 0;

        var result = WhisperMethods.Full(_context, parameters, samples, samples.Length);
        if (result != 0)
        {
            throw new InvalidOperationException($"whisper_full failed with {result}");
        }

        // One segment, as asked for, is decoded once from the library's own text; more, which it never gives with
        // single_segment, are joined.
        var count = WhisperMethods.SegmentCount(_context);
        if (count <= 1)
        {
            return count == 1 ? SegmentText(0) : string.Empty;
        }

        var text = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            text.Append(SegmentText(i));
        }

        return text.ToString();
    }

    /// <summary>A segment's text, decoded from the library's null-terminated UTF-8 with no copy of its bytes.</summary>
    private unsafe string SegmentText(int segment)
    {
        var text = (byte*)WhisperMethods.SegmentText(_context, segment);
        return text is null ? string.Empty : Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text));
    }

    public void Dispose()
    {
        if (_context == 0)
        {
            return;
        }

        WhisperMethods.Free(_context);
        _context = 0;
        Marshal.FreeCoTaskMem(_prompt);
        Marshal.FreeCoTaskMem(_language);
    }
}
