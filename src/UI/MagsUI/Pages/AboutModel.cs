using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// About (docs/app-ui.md "The Settings Window"): the version as stamped, the copyright and the licence, the
/// links to the repository and its issues, the open-source work the app uses with each one's licence, the game data's
/// sources by name, and "Licences", which shows the notices file shipped beside the executable.
/// </summary>
/// <param name="version">The informational version, as <c>0.4.1+&lt;sha&gt;</c>.</param>
/// <param name="readNotices">Reads <see cref="NoticesFile.Name"/>; null when it is missing or can't be read.</param>
internal sealed class AboutModel(string version, Func<string?> readNotices) : PageModel(SettingsPage.About), INotifyPropertyChanged
{
    /// <summary>The open-source work the app uses, in the notices file's order.</summary>
    public static IReadOnlyList<Credit> Credits { get; } =
    [
        new("Avalonia", "The windows", "MIT"),
        new("SkiaSharp and Skia", "Drawing the windows", "MIT; BSD-3-Clause"),
        new("HarfBuzzSharp and HarfBuzz", "Shaping the text", "MIT; Old MIT"),
        new("ANGLE", "Drawing through DirectX", "BSD-3-Clause"),
        new("MicroCom", "Avalonia's calls into Windows", "MIT"),
        new(".NET", "The runtime", "MIT"),
        new("System.CommandLine", "The console commands", "MIT"),
        new("Velopack", "The install and its updates", "MIT"),
        new("whisper.cpp and ggml", "Speech-to-text", "MIT"),
        new("OpenAI's Whisper model", "What speech-to-text knows of English", "MIT"),
        new("sherpa-onnx", "The speaking voice's engine", "Apache-2.0"),
        new("ONNX Runtime", "Running the voice's model", "MIT"),
        new("Kokoro and its voices", "The speaking voice", "Apache-2.0"),
        new("misaki's British lexicon", "How the voice says each word", "Apache-2.0"),
        new("SQLite", "The queries behind an answer", "Public domain"),
    ];

    private IReadOnlyList<string>? _notices;
    private bool _noticesMissing;
    private AboutLink? _linkFailed;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the link the player clicked, which the window opens in the browser.</summary>
    public event Action<AboutLink>? LinkRequested;

    /// <summary>The version, as the executables are stamped with it.</summary>
    public string Version { get; } = $"Version {version}";

    /// <summary>The copyright and the licence.</summary>
    public static string Copyright => "© NickHolmes-de. Mags is free software under the MIT licence.";

    /// <summary>Who the game data's sources are, credited by name with no licence claimed, since none was found (docs/security/cloud-services.md "UEX's Terms").</summary>
    public static string GameData => "The game data comes from UEX and scunpacked-data, with thanks. No licence was found for either, so none is claimed.";

    public ICommand OpenRepository => field ??= new RelayCommand(() => LinkRequested?.Invoke(AboutLink.Repository));

    public ICommand OpenIssues => field ??= new RelayCommand(() => LinkRequested?.Invoke(AboutLink.Issues));

    /// <summary>Why the last link did not open, with its address to copy; empty when there is nothing to say.</summary>
    public string LinkNote => _linkFailed is { } link
        ? $"The browser could not be opened. The address is {AboutLinks.Address(link).AbsoluteUri}"
        : "";

    /// <summary>
    /// Whether the browser <paramref name="opened"/> for <paramref name="link"/>: one not opened is said, with its
    /// address, until a link opens.
    /// </summary>
    public void ShowLinkOutcome(AboutLink link, bool opened)
    {
        _linkFailed = opened ? null : link;
        Raise(nameof(LinkNote));
    }

    /// <summary>Shows the notices file, read once from beside the executable.</summary>
    public ICommand ShowLicences => field ??= new RelayCommand(Show);

    /// <summary>The notices file's lines, once shown; empty before.</summary>
    public IReadOnlyList<string> Notices => _notices ?? [];

    /// <summary>Whether the notices file is shown.</summary>
    public bool NoticesShown => _notices is not null;

    /// <summary>Why the notices can't be shown; empty when there is nothing to say.</summary>
    public string NoticesNote => _noticesMissing
        ? $"{NoticesFile.Name} is missing beside the app, or can't be read. Each licence is in the repository too."
        : "";

    private void Show()
    {
        if (_notices is not null)
        {
            return;
        }

        if (readNotices() is { } text)
        {
            // A line an item, so that the list shows only the lines in view of a file of over 10,000.
            _notices = text.Split('\n');
            _noticesMissing = false;
        }
        else
        {
            _noticesMissing = true;
        }

        Raise(nameof(Notices));
        Raise(nameof(NoticesShown));
        Raise(nameof(NoticesNote));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A line of About's thank-you list: the work's <paramref name="Name"/>, what the app uses it for, and its licence.</summary>
internal sealed record Credit(string Name, string Use, string Licence);

/// <summary>
/// A link About offers, which the window opens in the browser. A link is one of these and never an address, so that the
/// UI opens only the fixed addresses it is built with (LOCAL-15).
/// </summary>
internal enum AboutLink
{
    /// <summary>The repository.</summary>
    Repository,

    /// <summary>The repository's issues, where a problem is reported.</summary>
    Issues,
}

/// <summary>The fixed addresses <see cref="AboutLink"/> names, and nothing else (LOCAL-15).</summary>
internal static class AboutLinks
{
    /// <summary>
    /// Opens <paramref name="link"/>'s address in the browser, through Windows' handler for HTTPS; false when it could
    /// not be started.
    /// </summary>
    public static bool Open(AboutLink link)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Address(link).AbsoluteUri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The address of <paramref name="link"/>.</summary>
    public static Uri Address(AboutLink link) => link switch
    {
        AboutLink.Repository => new Uri("https://github.com/NickHolmes-de/mags"),
        AboutLink.Issues => new Uri("https://github.com/NickHolmes-de/mags/issues"),
        _ => throw new ArgumentOutOfRangeException(nameof(link), link, "No address is built in for it."),
    };
}

/// <summary>The third-party notices, shipped beside the executable (docs/app-install.md "Building a Release").</summary>
internal static class NoticesFile
{
    /// <summary>The file's name, beside the executable.</summary>
    public const string Name = "THIRD-PARTY-NOTICES.txt";

    /// <summary>The file's text, read from beside the executable; null when it is missing or can't be read.</summary>
    public static string? Read()
    {
        try
        {
            return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Name));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
