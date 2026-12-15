using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Voice Files: voice's downloads (docs/voice.md "Setting Voice Up"). The page shows the app's offer, each
/// missing file's name, size and host and the total, and "Download" sends the player's consent to that offer by its ID.
/// While the downloads run it shows their share and "Cancel"; their end is said; and the offer is asked for again, so
/// that the page shows what is now in place. With nothing to fetch, it says every file is in place.
/// </summary>
internal sealed class VoiceFilesModel : PageModel, INotifyPropertyChanged
{
    private AppMessage.DownloadOffer? _offer;

    /// <param name="actions">The action running, which disables "Download" and carries the downloads' progress.</param>
    public VoiceFilesModel(ActionModel actions)
        : base(SettingsPage.VoiceFiles)
    {
        Actions = actions;
        Download = new RelayCommand(Consent);
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    Raise(nameof(CanDownload));
                    Raise(nameof(Downloading));
                    break;
                case nameof(ActionModel.Share):
                    Raise(nameof(Percent));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    // Raised whatever the kind, so that a refusal cleared by the next start leaves the page too.
                    Raise(nameof(EndText));
                    if ((e.PropertyName == nameof(ActionModel.LastEnded) ? actions.LastEnded?.Kind : actions.LastRefused?.Kind) == ActionKind.Downloads)
                    {
                        OfferWanted?.Invoke();
                    }

                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the page needs the app's offer again, as after the downloads end.</summary>
    public event Action? OfferWanted;

    /// <summary>Raised with the offer's ID when the player consents to it.</summary>
    public event Action<int>? DownloadRequested;

    /// <summary>The action running, whose "Cancel" the page shows while the downloads run.</summary>
    public ActionModel Actions { get; }

    /// <summary>Sends the player's consent to the offer shown.</summary>
    public ICommand Download { get; }

    /// <summary>Each download offered, as "name, size MB, from host".</summary>
    public IReadOnlyList<string> Downloads => _offer is { } offer ? [.. offer.Downloads.Select(Line)] : [];

    /// <summary>Whether the offer holds a download.</summary>
    public bool HasDownloads => _offer is { Downloads.Count: > 0 };

    /// <summary>What the page says above the list or in its place.</summary>
    public string Summary => _offer switch
    {
        null => "Checking voice's files…",
        { Downloads.Count: > 0 } offer => string.Create(CultureInfo.InvariantCulture, $"Voice needs these downloads, {Megabytes(offer.TotalBytes)} in all. Each is checked against the SHA-256 the app pins before it is kept."),
        _ => "Every one of voice's files is in place.",
    };

    /// <summary>Whether "Download" can be pressed: an offer holds a download, and no action runs.</summary>
    public bool CanDownload => HasDownloads && Actions.CanStart;

    /// <summary>Whether the downloads run.</summary>
    public bool Downloading => Actions.Running == ActionKind.Downloads;

    /// <summary>The share of the downloads done, from 0 to 100.</summary>
    public double Percent => (Actions.Share ?? 0) * 100;

    /// <summary>How the last downloads ended, or why they did not start; empty when there is nothing to say.</summary>
    public string EndText => (Actions.LastEnded, Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.Downloads, Reason: ActionRefusal.OfferNotCurrent }) => "What is missing changed, so nothing was fetched. Check the list and download again.",
        (_, { Kind: ActionKind.Downloads, Reason: ActionRefusal.AnotherRuns }) => "Something else is running. Download once it ends.",
        ({ Kind: ActionKind.Downloads, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "The last downloads finished.",
            ActionOutcome.Cancelled => "The last downloads were cancelled, and what was being written was deleted.",
            ActionOutcome.CheckFailed => "In the last downloads, a file was not the one pinned, so it was deleted.",
            _ => "In the last downloads, one failed, so not every file was fetched.",
        },
        _ => "",
    };

    /// <summary>The page was opened: the offer is asked for again, so that it shows what is in place now.</summary>
    public void Opened() => OfferWanted?.Invoke();

    /// <summary>Shows the offer the app sent; null while the window waits for one, as after it connected again.</summary>
    public void Show(AppMessage.DownloadOffer? offer)
    {
        _offer = offer;
        Raise(nameof(Downloads));
        Raise(nameof(HasDownloads));
        Raise(nameof(Summary));
        Raise(nameof(CanDownload));
    }

    private void Consent()
    {
        if (CanDownload && _offer is { } offer)
        {
            DownloadRequested?.Invoke(offer.OfferId);
        }
    }

    private static string Line(OfferedDownload download) =>
        string.Create(CultureInfo.InvariantCulture, $"{download.Name}, {Megabytes(download.Bytes)}, from {download.Host}");

    private static string Megabytes(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0} MB");

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
