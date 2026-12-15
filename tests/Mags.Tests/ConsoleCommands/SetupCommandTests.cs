using System.Net;
using System.Security.Cryptography;
using System.Text;
using Mags.ConsoleCommands;
using Mags.Voice.Recognition;
using Mags.VoiceFiles;

namespace Mags.Tests.ConsoleCommands;

public sealed class SetupCommandTests : IDisposable
{
    private static readonly byte[] ModelBytes = Encoding.UTF8.GetBytes("a made-up speech model");

    private static readonly SetupFiles Files = new(
        Download("ggml-base.en.bin", ModelBytes, "https://models.example/ggml-base.en.bin"));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "qm-setup-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _output = new();
    private readonly FakeHost _host = new();

    public SetupCommandTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        _output.Dispose();
        _host.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Run_TheModelMissing_FetchesAndKeepsIt()
    {
        _host.Serve(Files.Model.Address, ModelBytes);

        Assert.Equal(0, await RunAsync("y"));

        Assert.Equal(ModelBytes, File.ReadAllBytes(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Equal(1, _host.Requests);
        Assert.Contains("ggml-base.en.bin, 0 MB, from models.example", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_AFileThatFailsItsPin_IsDeleted()
    {
        _host.Serve(Files.Model.Address, Encoding.UTF8.GetBytes("another speech model"));

        Assert.Equal(1, await RunAsync("y"));

        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Contains("not the file pinned, so it was deleted", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_AFileThatFailsItsPin_IsReplacedByTheOnePinned()
    {
        File.WriteAllText(Path.Combine(_folder, "ggml-base.en.bin"), "an old speech model");
        _host.Serve(Files.Model.Address, ModelBytes);

        Assert.Equal(0, await RunAsync("y"));

        Assert.Equal(ModelBytes, File.ReadAllBytes(Path.Combine(_folder, "ggml-base.en.bin")));
    }

    [Fact]
    public async Task Run_EveryFileInPlace_FetchesNothing()
    {
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);

        Assert.Equal(0, await RunAsync(string.Empty));

        Assert.Equal(0, _host.Requests);
        Assert.Contains("Nothing to fetch", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("n")]
    public async Task Run_AnswerNo_FetchesNothing(string answer)
    {
        Assert.Equal(1, await RunAsync(answer));

        Assert.Equal(0, _host.Requests);
        Assert.Contains("Nothing was fetched", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_RedirectedInput_FetchesNothing()
    {
        Assert.Equal(1, await RunAsync("y", interactive: false));

        Assert.Equal(0, _host.Requests);
        Assert.Contains("not from a file or a pipe", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ALengthOverTheBound_IsRefused()
    {
        _host.Serve(Files.Model.Address, [.. ModelBytes, 0]);

        Assert.Equal(1, await RunAsync("y"));

        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Contains("larger than the file pinned", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_ABodyOverTheBoundWithNoLength_IsCutAndDeleted()
    {
        _host.Serve(Files.Model.Address, [.. ModelBytes, .. ModelBytes], sendLength: false);

        Assert.Equal(1, await RunAsync("y"));

        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Contains("larger than the file pinned", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_TheHostFails_KeepsNothing()
    {
        _host.Serve(Files.Model.Address, [], HttpStatusCode.NotFound);

        Assert.Equal(1, await RunAsync("y"));

        Assert.Contains("not fetched, since the host answered 404", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_ADownloadLeftByACrash_IsCleared()
    {
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);
        File.WriteAllText(Path.Combine(_folder, "ggml-base.en.bin.abc" + ModelDownloader.PartExtension), "half");

        await RunAsync(string.Empty);

        AssertNothingLeft();
    }

    private async Task<int> RunAsync(string answers, bool interactive = true)
    {
        using var downloader = new ModelDownloader(_host);
        using var input = new StringReader(answers);
        var setup = new SetupCommand(Files, _folder, downloader, interactive, input, _output);
        return await setup.RunAsync(CancellationToken.None);
    }

    private void AssertNothingLeft()
    {
        Assert.Empty(Directory.GetFiles(_folder, "*" + ModelDownloader.PartExtension));
    }


    private static PinnedFile Pin(string name, byte[] bytes) => new(name, Convert.ToHexStringLower(SHA256.HashData(bytes)));

    private static PinnedDownload Download(string name, byte[] bytes, string address) => new(Pin(name, bytes), new Uri(address), bytes.Length);

    /// <summary>Serves made-up files by address, and counts the requests.</summary>
    private sealed class FakeHost : HttpMessageHandler
    {
        private readonly Dictionary<Uri, (byte[] Body, HttpStatusCode Status, bool SendLength)> _files = [];

        public int Requests { get; private set; }

        public void Serve(Uri address, byte[] body, HttpStatusCode status = HttpStatusCode.OK, bool sendLength = true) =>
            _files[address] = (body, status, sendLength);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (!_files.TryGetValue(request.RequestUri!, out var file))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            }

            HttpContent content = file.SendLength ? new ByteArrayContent(file.Body) : new StreamContent(new UnsizedStream(file.Body));
            return Task.FromResult(new HttpResponseMessage(file.Status) { Content = content, RequestMessage = request });
        }
    }

    /// <summary>A stream that can't say its length, as a chunked response's body can't.</summary>
    private sealed class UnsizedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

}
