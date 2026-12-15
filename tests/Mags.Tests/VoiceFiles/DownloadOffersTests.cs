using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Mags.App.Actions;
using Mags.Logging;
using Mags.Protocol;
using Mags.Tests.Voice;
using Mags.Voice.Recognition;
using Mags.VoiceFiles;

namespace Mags.Tests.VoiceFiles;

public sealed class DownloadOffersTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly byte[] ModelBytes = Encoding.UTF8.GetBytes("a made-up speech model");

    private static readonly SetupFiles Files = new(
        Download("ggml-base.en.bin", ModelBytes, "https://models.example/ggml-base.en.bin"));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "qm-offers-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeHost _host = new();
    private readonly ModelDownloader _downloader;
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly SemaphoreSlim _postedCount = new(0);
    private readonly List<AppMessage> _sent = [];
    private readonly ActionRunner _runner;
    private readonly DownloadOffers _offers;

    public DownloadOffersTests()
    {
        Directory.CreateDirectory(_folder);
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _downloader = new ModelDownloader(_host);
        _runner = new ActionRunner(Post, _sent.Add, new TimerTime(), _log);
        _offers = new DownloadOffers(new VoiceDownloads(Files, _folder, _downloader), _runner, Post, _sent.Add, _log);
    }

    public void Dispose()
    {
        _runner.Dispose();
        _downloader.Dispose();
        _host.Dispose();
        _postedCount.Dispose();
        _log.Dispose();
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Offer_FilesMissing_SendsEachWithItsSizeAndHostAndTheTotal()
    {
        _offers.Offer();
        var offer = await NextAsync<AppMessage.DownloadOffer>();

        Assert.Equal(
            [new OfferedDownload("ggml-base.en.bin", ModelBytes.Length, "models.example")],
            offer.Downloads);
        Assert.Equal(ModelBytes.Length, offer.TotalBytes);
        Assert.Equal(0, _host.Requests);
    }

    [Fact]
    public async Task Offer_EveryFileInPlace_OffersNothing()
    {
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);

        _offers.Offer();
        var offer = await NextAsync<AppMessage.DownloadOffer>();

        Assert.Empty(offer.Downloads);
    }

    [Fact]
    public async Task Start_TheOfferMade_DownloadsItWithProgressAndKeepsIt()
    {
        _host.Serve(Files.Model.Address, ModelBytes);
        var offer = await OfferAsync();

        _offers.Start(offer.OfferId);
        var ended = await NextAsync<AppMessage.ActionEnded>();

        Assert.Equal(ActionOutcome.Done, ended.Outcome);
        Assert.Equal(ActionKind.Downloads, ended.Kind);
        Assert.Contains(new AppMessage.ActionProgress(ended.Id, new ActionStep.Share(1)), _sent);
        Assert.Equal(ModelBytes, File.ReadAllBytes(Path.Combine(_folder, "ggml-base.en.bin")));
        AssertNothingLeft();
    }

    [Fact]
    public async Task Start_AnOfferNoLongerMatchingWhatIsMissing_IsRefusedAndFetchesNothing()
    {
        var offer = await OfferAsync();
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);

        _offers.Start(offer.OfferId);

        Assert.Equal(new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent), await NextAsync<AppMessage.ActionRefused>());
        Assert.Equal(0, _host.Requests);
        Assert.False(_runner.IsRunning);
    }

    [Fact]
    public async Task Start_AnIdNotGiven_IsRefused()
    {
        var offer = await OfferAsync();

        _offers.Start(offer.OfferId + 1);

        Assert.Equal(new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent), _sent[^1]);
        Assert.Contains("The action Downloads was refused, since its offer is not current", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_AfterTheWindowWent_IsRefused()
    {
        var offer = await OfferAsync();

        _offers.WindowGone();
        _offers.Start(offer.OfferId);

        Assert.Equal(new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent), _sent[^1]);
    }

    [Fact]
    public async Task Start_TheSameOfferTwice_IsRefusedTheSecondTime()
    {
        _host.Serve(Files.Model.Address, ModelBytes);
        var offer = await OfferAsync();
        _offers.Start(offer.OfferId);
        await NextAsync<AppMessage.ActionEnded>();

        _offers.Start(offer.OfferId);

        Assert.Equal(new AppMessage.ActionRefused(ActionKind.Downloads, ActionRefusal.OfferNotCurrent), _sent[^1]);
    }

    [Fact]
    public async Task Offer_TwiceForTheSameFiles_KeepsItsIdSoTheFirstShownCanBeConsentedTo()
    {
        _host.Serve(Files.Model.Address, ModelBytes);
        var first = await OfferAsync();
        var second = await OfferAsync();

        _offers.Start(first.OfferId);

        Assert.Equal(first.OfferId, second.OfferId);
        Assert.Equal(ActionOutcome.Done, (await NextAsync<AppMessage.ActionEnded>()).Outcome);
    }

    [Fact]
    public async Task Start_WhileSetupFetches_EndsFailedAndFetchesNothing()
    {
        _host.Serve(Files.Model.Address, ModelBytes);
        var offer = await OfferAsync();
        using var setup = new VoiceDownloads(Files, _folder, _downloader).Hold();

        _offers.Start(offer.OfferId);

        Assert.Equal(ActionOutcome.Failed, (await NextAsync<AppMessage.ActionEnded>()).Outcome);
        Assert.Equal(0, _host.Requests);
    }

    [Fact]
    public async Task Start_AFileThatFailsItsPin_EndsCheckFailedAndKeepsNothing()
    {
        _host.Serve(Files.Model.Address, Encoding.UTF8.GetBytes("another speech model"));
        var offer = await OfferAsync();

        _offers.Start(offer.OfferId);

        Assert.Equal(ActionOutcome.CheckFailed, (await NextAsync<AppMessage.ActionEnded>()).Outcome);
        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        AssertNothingLeft();
    }

    [Fact]
    public async Task Start_TheHostFails_EndsFailed()
    {
        _host.Serve(Files.Model.Address, [], HttpStatusCode.NotFound);
        var offer = await OfferAsync();

        _offers.Start(offer.OfferId);

        Assert.Equal(ActionOutcome.Failed, (await NextAsync<AppMessage.ActionEnded>()).Outcome);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Cancel_WhileDownloading_EndsCancelledAndDeletesWhatWasWritten()
    {
        _host.Serve(Files.Model.Address, ModelBytes, stall: true);
        var offer = await OfferAsync();
        _offers.Start(offer.OfferId);
        var started = await NextAsync<AppMessage.ActionStarted>();
        await _host.Stalled.WaitAsync(Wait, TestContext.Current.CancellationToken);

        _runner.Cancel(started.Id);

        Assert.Equal(ActionOutcome.Cancelled, (await NextAsync<AppMessage.ActionEnded>()).Outcome);
        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        AssertNothingLeft();
    }

    private async Task<AppMessage.DownloadOffer> OfferAsync()
    {
        _offers.Offer();
        return await NextAsync<AppMessage.DownloadOffer>();
    }

    /// <summary>Runs what is posted to the dispatcher until a message of <typeparamref name="T"/> is sent after the call.</summary>
    private async Task<T> NextAsync<T>()
        where T : AppMessage
    {
        var from = _sent.Count;
        while (true)
        {
            if (_sent.Skip(from).OfType<T>().FirstOrDefault() is { } found)
            {
                return found;
            }

            Assert.True(await _postedCount.WaitAsync(Wait, TestContext.Current.CancellationToken), $"No {typeof(T).Name} was sent");
            Assert.True(_posted.TryDequeue(out var item));
            item();
        }
    }

    private void Post(Action item)
    {
        _posted.Enqueue(item);
        _postedCount.Release();
    }

    private void AssertNothingLeft() =>
        Assert.Empty(Directory.GetFiles(_folder, "*" + ModelDownloader.PartExtension));

    private static PinnedFile Pin(string name, byte[] bytes) => new(name, Convert.ToHexStringLower(SHA256.HashData(bytes)));

    private static PinnedDownload Download(string name, byte[] bytes, string address) => new(Pin(name, bytes), new Uri(address), bytes.Length);

    /// <summary>Serves made-up files by address, counts the requests, and can stall a body after its first byte until cancelled.</summary>
    private sealed class FakeHost : HttpMessageHandler
    {
        private readonly Dictionary<Uri, (byte[] Body, HttpStatusCode Status, bool Stall)> _files = [];
        private readonly SemaphoreSlim _stalled = new(0);

        public int Requests { get; private set; }

        public SemaphoreSlim Stalled => _stalled;

        public void Serve(Uri address, byte[] body, HttpStatusCode status = HttpStatusCode.OK, bool stall = false) =>
            _files[address] = (body, status, stall);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (!_files.TryGetValue(request.RequestUri!, out var file))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            }

            HttpContent content = file.Stall ? new StreamContent(new StallingStream(file.Body, _stalled)) : new ByteArrayContent(file.Body);
            return Task.FromResult(new HttpResponseMessage(file.Status) { Content = content, RequestMessage = request });
        }

        protected override void Dispose(bool disposing)
        {
            _stalled.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Gives its first byte, then waits until the read is cancelled.</summary>
    private sealed class StallingStream(byte[] bytes, SemaphoreSlim stalled) : Stream
    {
        private bool _gave;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_gave)
            {
                _gave = true;
                buffer.Span[0] = bytes[0];
                return 1;
            }

            stalled.Release();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
