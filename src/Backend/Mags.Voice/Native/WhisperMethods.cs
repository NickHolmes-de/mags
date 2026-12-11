using System.Runtime.InteropServices;

namespace Mags.Voice.Native;

/// <summary>
/// The calls into <c>whisper.cpp</c>'s C API, release <c>b5907</c> (ADR 0013), source-generated with
/// <c>LibraryImport</c> so that they need no reflection under NativeAOT. <see cref="Bind"/> loads the DLLs by their
/// full paths once <see cref="Recognition.SpeechFiles"/> has checked them, and binds the names here to those handles,
/// so that no other copy on the search path is ever called.
/// </summary>
internal static partial class WhisperMethods
{
    public const string Whisper = "whisper";
    public const string Ggml = "ggml";
    public const string GgmlBase = "ggml-base";

    /// <summary>
    /// Loads the three DLLs from <paramref name="folder"/> by their full paths, in the order they depend on each other,
    /// so that each one's imports find the one already loaded, and binds this class's calls to them. Once in the
    /// process: the DLLs stay loaded, as Windows keeps them.
    /// </summary>
    public static void Bind(string folder) => NativeLibraries.Load(folder, GgmlBase, Ggml, Whisper);

    /// <summary><c>WHISPER_SAMPLING_GREEDY</c>.</summary>
    public const int SamplingGreedy = 0;

    /// <summary><c>ggml_log_callback</c>: <c>void (*)(enum ggml_log_level, const char *, void *)</c>.</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void LogCallback(int level, nint text, nint userData);

    /// <summary><c>struct whisper_context_params</c>, 48 bytes on x64. A C <c>bool</c> is one byte.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ContextParams
    {
        public byte UseGpu;
        public byte FlashAttn;
        public int GpuDevice;
        public byte DtwTokenTimestamps;
        public int DtwAheadsPreset;
        public int DtwNTop;
        public nuint DtwAheadsCount;
        public nint DtwAheads;
        public nuint DtwMemSize;
    }

    /// <summary>
    /// <c>struct whisper_full_params</c> of release <c>b5907</c>, 304 bytes on x64, field for field, so that it can be
    /// passed by value. A C <c>bool</c> is one byte; a test checks the size and the offsets of the fields set.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FullParams
    {
        public int Strategy;
        public int NThreads;
        public int NMaxTextCtx;
        public int OffsetMs;
        public int DurationMs;
        public byte Translate;
        public byte NoContext;
        public byte NoTimestamps;
        public byte SingleSegment;
        public byte PrintSpecial;
        public byte PrintProgress;
        public byte PrintRealtime;
        public byte PrintTimestamps;
        public byte TokenTimestamps;
        public float TholdPt;
        public float TholdPtsum;
        public int MaxLen;
        public byte SplitOnWord;
        public int MaxTokens;
        public byte DebugMode;
        public int AudioCtx;
        public byte TdrzEnable;
        public nint SuppressRegex;
        public nint InitialPrompt;
        public byte CarryInitialPrompt;
        public nint PromptTokens;
        public int PromptNTokens;
        public nint Language;
        public byte DetectLanguage;
        public byte SuppressBlank;
        public byte SuppressNst;
        public float Temperature;
        public float MaxInitialTs;
        public float LengthPenalty;
        public float TemperatureInc;
        public float EntropyThold;
        public float LogprobThold;
        public float NoSpeechThold;
        public int GreedyBestOf;
        public int BeamSize;
        public float BeamPatience;
        public nint NewSegmentCallback;
        public nint NewSegmentCallbackUserData;
        public nint ProgressCallback;
        public nint ProgressCallbackUserData;
        public nint EncoderBeginCallback;
        public nint EncoderBeginCallbackUserData;
        public nint AbortCallback;
        public nint AbortCallbackUserData;
        public nint LogitsFilterCallback;
        public nint LogitsFilterCallbackUserData;
        public nint GrammarRules;
        public nuint NGrammarRules;
        public nuint IStartRule;
        public float GrammarPenalty;
        public byte Vad;
        public nint VadModelPath;
        public float VadThreshold;
        public int VadMinSpeechDurationMs;
        public int VadMinSilenceDurationMs;
        public float VadMaxSpeechDurationS;
        public int VadSpeechPadMs;
        public float VadSamplesOverlap;
    }

    [LibraryImport(Whisper, EntryPoint = "whisper_context_default_params")]
    public static partial ContextParams ContextDefaultParams();

    [LibraryImport(Whisper, EntryPoint = "whisper_init_from_file_with_params", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint InitFromFile(string pathModel, ContextParams parameters);

    [LibraryImport(Whisper, EntryPoint = "whisper_full_default_params")]
    public static partial FullParams FullDefaultParams(int strategy);

    [LibraryImport(Whisper, EntryPoint = "whisper_full")]
    public static partial int Full(nint context, FullParams parameters, ReadOnlySpan<float> samples, int sampleCount);

    [LibraryImport(Whisper, EntryPoint = "whisper_full_n_segments")]
    public static partial int SegmentCount(nint context);

    [LibraryImport(Whisper, EntryPoint = "whisper_full_get_segment_text")]
    public static partial nint SegmentText(nint context, int segment);

    /// <summary>
    /// The tokens of <paramref name="text"/>, as <c>whisper_full</c> tokenises its initial prompt: their count, or its
    /// negative when <paramref name="tokens"/> is too short for them.
    /// </summary>
    [LibraryImport(Whisper, EntryPoint = "whisper_tokenize", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Tokenize(nint context, string text, Span<int> tokens, int maxTokens);

    /// <summary>The model's text context; <c>whisper_full</c> keeps at most half of it of a prompt.</summary>
    [LibraryImport(Whisper, EntryPoint = "whisper_n_text_ctx")]
    public static partial int TextContext(nint context);

    [LibraryImport(Whisper, EntryPoint = "whisper_free")]
    public static partial void Free(nint context);

    [LibraryImport(Whisper, EntryPoint = "whisper_log_set")]
    public static partial void WhisperLogSet(nint callback, nint userData);

    [LibraryImport(GgmlBase, EntryPoint = "ggml_log_set")]
    public static partial void GgmlLogSet(nint callback, nint userData);

    /// <summary>Registers the best CPU variant (<c>ggml-cpu-*.dll</c>) found in a folder; the library itself loads none.</summary>
    [LibraryImport(Ggml, EntryPoint = "ggml_backend_load_all_from_path", StringMarshalling = StringMarshalling.Utf8)]
    public static partial void BackendLoadAllFromPath(string folder);

    /// <summary>The devices registered; with none, the model's load would abort the process.</summary>
    [LibraryImport(Ggml, EntryPoint = "ggml_backend_dev_count")]
    public static partial nuint BackendDeviceCount();
}
