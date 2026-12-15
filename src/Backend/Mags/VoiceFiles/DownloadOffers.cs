using Mags.App.Actions;
using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Recognition;

namespace Mags.VoiceFiles;

/// <summary>
/// The Voice Files page's downloads in the background app (ADR 0052, CLOUD-12, LOCAL-13): the window asks
/// for an offer, the app answers each missing file's name, size and host with an offer ID, and the player's consent
/// names that ID. The app then downloads exactly what it offered, as an action that runs to its end when the window
/// goes, or refuses an ID it did not give the window connected now, or an offer that no longer matches what is
/// missing. Files are read whole to check them, so what is missing is worked out off the dispatcher. Every member is
/// called on the dispatcher.
/// </summary>
/// <param name="post">Posts an item to the dispatcher, which does nothing once the app stops.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class DownloadOffers(VoiceDownloads downloads, ActionRunner runner, Action<Action> post, Action<AppMessage> send, AppLog log)
{
    // The offer last sent to the window connected now, and the connection it was made for, so that an answer worked
    // out off the dispatcher reaches only the window that asked.
    private (int Id, IReadOnlyList<PinnedDownload> Downloads)? _offer;
    private int _lastOfferId;
    private int _connection;

    /// <summary>Works out what is missing, off the dispatcher, and sends the window an offer of it.</summary>
    public void Offer()
    {
        var connection = _connection;
        _ = Task.Run(downloads.Missing).ContinueWith(
            missing => post(() =>
            {
                if (connection != _connection || !missing.IsCompletedSuccessfully)
                {
                    return;
                }

                // An offer of the same downloads keeps its ID, so that a consent to the one shown first is not refused
                // because the window asked twice.
                var offered = missing.Result;
                var id = _offer is { } shown && Same(offered, shown.Downloads) ? shown.Id : ++_lastOfferId;
                _offer = (id, offered);
                send(new AppMessage.DownloadOffer(
                    id,
                    [.. offered.Select(d => new OfferedDownload(d.File.Name, d.Size, d.Address.Host))],
                    offered.Sum(d => d.Size)));
            }),
            TaskScheduler.Default);
    }

    /// <summary>
    /// The player consented to the offer <paramref name="offerId"/>: once what is missing is worked out again, off the
    /// dispatcher, the downloads start if it is still what was offered, and are refused if not. An offer is used once.
    /// </summary>
    public void Start(int offerId)
    {
        if (_offer is not { } offer || offer.Id != offerId)
        {
            Refuse();
            return;
        }

        _offer = null;
        var connection = _connection;
        _ = Task.Run(downloads.Missing).ContinueWith(
            missing => post(() =>
            {
                // A window that went is told nothing, so that the one connected now hears of no consent it did not give.
                if (connection != _connection)
                {
                    return;
                }

                if (!missing.IsCompletedSuccessfully || !Same(missing.Result, offer.Downloads))
                {
                    Refuse();
                    return;
                }

                runner.Start(new AppAction(ActionKind.Downloads, WhenWindowGoes.RunOn, (progress, token) => FetchAsync(offer.Downloads, progress, token)));
            }),
            TaskScheduler.Default);
    }

    /// <summary>The window's connection went: its offer can no longer be consented to.</summary>
    public void WindowGone()
    {
        _connection++;
        _offer = null;
    }

    /// <summary>
    /// Fetches each download offered, in turn, with the share of all their bytes as the progress, and moves each into
    /// place on a match. One that fails does not stop the next. A cancel deletes what was being written, as a failure
    /// does, and leaves in place what was already kept.
    /// </summary>
    private async Task<ActionOutcome> FetchAsync(IReadOnlyList<PinnedDownload> offered, IProgress<ActionStep> progress, CancellationToken cancellation)
    {
        using var hold = downloads.Hold();
        if (hold is null)
        {
            log.Info("The downloads did not start, since voice's files are being fetched by mags setup");
            return ActionOutcome.Failed;
        }

        downloads.ClearUnfinished();
        var total = Math.Max(1, offered.Sum(d => d.Size));
        long before = 0;
        var checkFailed = false;
        var failed = false;
        foreach (var download in offered)
        {
            // Before each download, never after the last, so that files already kept are never reported as cancelled.
            cancellation.ThrowIfCancellationRequested();
            var done = before;
            var result = await downloads.FetchAsync(download, written => progress.Report(new ActionStep.Share((double)(done + written) / total)), cancellation);
            before += download.Size;
            switch (result.Outcome)
            {
                case DownloadOutcome.Checked:
                    failed |= downloads.KeepModel(result.Path!) is not null;
                    break;
                case DownloadOutcome.FailedPin or DownloadOutcome.TooLarge:
                    checkFailed = true;
                    break;
                default:
                    failed = true;
                    break;
            }
        }

        return checkFailed ? ActionOutcome.CheckFailed : failed ? ActionOutcome.Failed : ActionOutcome.Done;
    }

    private void Refuse()
    {
        log.Info($"The action {ActionKind.Downloads} was refused, since its offer is not current");
        send(new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent));
    }

    private static bool Same(IReadOnlyList<PinnedDownload> now, IReadOnlyList<PinnedDownload> offered) => now.SequenceEqual(offered);
}
