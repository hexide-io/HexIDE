using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HexIDE.AddinPacker;
using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

/// <summary>#315: a revocation either applies, or says that it didn't.</summary>
public sealed class RevocationReliabilityTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hexide-revreliable-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _root = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public RevocationReliabilityTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _root.Dispose();
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private static string? Refusal(RevocationStore store, string publisher = "bad-publisher") =>
        store.IsRevoked("hash", publisher, "inter", isFirstParty: false, null, null);

    private (byte[], string) Signed(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return (bytes, PackageCrypto.Sign(_root, bytes));
    }

    private RevocationStore Store(Func<string, TimeSpan, string?, FetchedList?> fetch) =>
        new(PackageCrypto.ExportPublicKey(_root), _dir, fetch);

    private const string Good = """{ "issuedUtc": "2020-01-01T00:00:00Z", "revoked": { "manifestHashes": [], "publisherIds": ["bad-publisher"], "intermediateIds": [] } }""";

    private static string List(string publishers, string issued = "\"2021-01-01T00:00:00Z\"") =>
        "{ \"issuedUtc\": " + issued + ", \"revoked\": { \"manifestHashes\": [], " + publishers + "\"intermediateIds\": [] } }";

    private const string Both = "\"publisherIds\": [\"bad-publisher\", \"worse\"], ";

    // Each is newer than the good list, root-signed, and means to revoke at least what it did. In 0.11.0 every one of them was
    // reported as checked, and all but the unreadable time replaced the good list, losing or breaking its revocation.
    public static TheoryData<string, string> ListsThatCannotBeReadInFull => new()
    {
        { "an unreadable time", List(Both, "\"2021-13-45\"") },
        { "an empty time", List(Both, "\"\"") },
        { "a null time", List(Both, "null") },
        { "no time", """{ "revoked": { "manifestHashes": [], "publisherIds": ["bad-publisher", "worse"], "intermediateIds": [] } }""" },
        { "a null set", List("\"publisherIds\": null, ") },
        { "a missing set", List("\"publisherId\": [\"bad-publisher\", \"worse\"], ") },
        { "a set given twice", List(Both + "\"publisherIds\": [], ") },
        { "a null revoked", """{ "issuedUtc": "2021-01-01T00:00:00Z", "revoked": null }""" },
        { "no revoked", """{ "issuedUtc": "2021-01-01T00:00:00Z", "revokd": { "publisherIds": ["bad-publisher"] } }""" },
        { "an empty id", List("\"publisherIds\": [\"\", \"worse\"], ") },
        { "a null id", List("\"publisherIds\": [null, \"worse\"], ") },
        { "an id with a look-alike letter", List("\"publisherIds\": [\"bad-publisher\", \"\\u212Aelvin\"], ") },
        { "an id with a space", List("\"publisherIds\": [\"bad-publisher \", \"worse\"], ") },
        { "an empty intermediate id", """{ "issuedUtc": "2021-01-01T00:00:00Z", "revoked": { "manifestHashes": [], "publisherIds": ["bad-publisher"], "intermediateIds": [""] } }""" },
        { "a build hash that is not one", """{ "issuedUtc": "2021-01-01T00:00:00Z", "revoked": { "manifestHashes": ["a1b2"], "publisherIds": ["bad-publisher"], "intermediateIds": [] } }""" },
        { "a key fingerprint that is not one", List("\"keyFingerprints\": [\"A1B2\"], " + Both) },
        { "not a list", "[1, 2, 3]" },
    };

    [Theory]
    [MemberData(nameof(ListsThatCannotBeReadInFull))]
    public void A_signed_list_that_cannot_be_read_in_full_changes_nothing_and_fails_the_check(string mistake, string json)
    {
        var server = new Server(Signed(Good), "\"v1\"");
        var store = Store(server.Answer);
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Applied);
        var issued = store.ActiveIssuedUtc;
        using var log = new ErrorLog();

        server.Serve(Signed(json), "\"v2\"");
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Failed, mistake);
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Failed, "a second look at the same list must not read as success");

        store.Checks.LastAttemptFailed.Should().BeTrue("Options says checked from this");
        store.ActiveIssuedUtc.Should().Be(issued);
        Refusal(store).Should().Be("publisher revoked", "an earlier revocation still stands");
        Refusal(Store(server.Answer)).Should().Be("publisher revoked", "and after a restart, from the cache");
        log.Errors.Should().Contain(message => message.Contains("root-signed revocation list was refused"));
        PackageSigner.RevocationListProblems(Encoding.UTF8.GetBytes(json)).Should().NotBeEmpty("the packer won't sign what HexIDE would refuse");

        server.Serve(Signed(List(Both)), "\"v3\"");
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Applied, "the corrected list gets through");
        Refusal(store, "worse").Should().Be("publisher revoked");
        store.Checks.LastAttemptFailed.Should().BeFalse();
    }

    [Theory]
    [InlineData("older", "2019-01-01T00:00:00Z", "\"publisherIds\": [], ")]
    [InlineData("older, though it says the same", "2019-01-01T00:00:00Z", "\"publisherIds\": [\"bad-publisher\"], ")]
    [InlineData("changed without a new time", "2020-01-01T00:00:00Z", Both)]
    [InlineData("emptied without a new time", "2020-01-01T00:00:00Z", "\"publisherIds\": [], ")]
    public void A_list_that_was_not_used_never_counts_as_checked(string why, string issued, string publishers)
    {
        var server = new Server(Signed(Good), "\"v1\"");
        var store = Store(server.Answer);
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Applied);

        server.Serve(Signed(List(publishers, $"\"{issued}\"")), "\"v2\"");
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Failed, why);
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Failed, "a kept validator would turn this into 'not modified'");

        store.Checks.LastAttemptFailed.Should().BeTrue();
        Refusal(store).Should().Be("publisher revoked");
        Refusal(store, "worse").Should().BeNull();
    }

    // Re-signing gives other bytes and another signature for the same list, as #4534 did.
    [Fact]
    public void The_list_in_use_served_again_in_another_form_counts_as_checked()
    {
        var server = new Server(Signed(Good), "\"v1\"");
        var store = Store(server.Answer);
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Applied);

        server.Serve(Signed(List("\"publisherIds\": [\"BAD-publisher\", \"bad-publisher\"], ", "\"2020-01-01T00:00:00+00:00\"")), "\"v2\"");

        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Unchanged);
        store.Checks.LastAttemptFailed.Should().BeFalse();
        server.LastValidator.Should().Be("\"v1\"");
        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Unchanged);
        server.LastValidator.Should().Be("\"v2\"");
    }

    [Fact]
    public void A_field_this_build_does_not_know_is_skipped_and_the_rest_applies()
    {
        var json = """{ "schema": 9, "issuedUtc": "2021-01-01T00:00:00Z", "nextUpdateUtc": "2021-02-01T00:00:00Z", "revoked": { "manifestHashes": [], "publisherIds": ["bad-publisher"], "intermediateIds": [], "laterKind": ["x"] } }""";
        var store = Store(new Server(Signed(json), null).Answer);

        store.RefreshFromUrl("u", Second).Should().Be(RevocationRefresh.Applied, "a newer list must still reach an older build");

        Refusal(store).Should().Be("publisher revoked");
    }

    // ── Which list a start uses (#308) ────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("cut short")]
    [InlineData("signed by another root")]
    public void A_cache_that_cannot_be_used_leaves_the_bundled_list_in_force_not_none(string cache)
    {
        var path = Path.Combine(_dir, "revocations-cache.signed");
        if (cache != "missing")
        {
            _ = new RevocationStore(PackageCrypto.ExportPublicKey(_root), _dir, new Server(Signed(Good), null).Answer)
                .RefreshFromUrl("u", Second);
            File.Exists(path).Should().BeTrue();
        }
        if (cache == "empty") File.WriteAllBytes(path, []);
        if (cache == "cut short") File.WriteAllBytes(path, File.ReadAllBytes(path)[..20]);

        var store = new RevocationStore(TrustAnchors.RootPublicKey, _dir);

        store.ActiveIssuedUtc.Should().NotBeEmpty().And.Be(store.LoadBundled()!.IssuedUtc);
    }

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    // Answers as a web server does: nothing new when the client's validator is the list it has.
    private sealed class Server((byte[] Json, string Signature) list, string? validator)
    {
        private FetchedList _list = new(list.Json, list.Signature, validator);
        public string? LastValidator { get; private set; }

        public void Serve((byte[] Json, string Signature) next, string? nextValidator) => _list = new(next.Json, next.Signature, nextValidator);

        public FetchedList? Answer(string url, TimeSpan timeout, string? sent)
        {
            LastValidator = sent;
            return sent is not null && sent == _list.Validator ? null : _list;
        }
    }

    private sealed class ErrorLog : Serilog.Core.ILogEventSink, IDisposable
    {
        private readonly Serilog.ILogger _previous = Serilog.Log.Logger;
        public List<string> Errors { get; } = [];
        public ErrorLog() => Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(this).CreateLogger();
        public void Emit(Serilog.Events.LogEvent logEvent)
        {
            if (logEvent.Level == Serilog.Events.LogEventLevel.Error) Errors.Add(logEvent.RenderMessage());
        }
        public void Dispose() => Serilog.Log.Logger = _previous;
    }

    // ── The fetch's size ──────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task An_oversized_answer_fails_the_check_and_one_that_fits_applies(bool oversized, bool chunked)
    {
        var (json, sig) = Signed(Good + new string(' ', oversized ? Oversized : 1000));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var stop = new CancellationTokenSource();
        var sent = new long[1];
        var server = Serve(listener, json, Encoding.ASCII.GetBytes(sig), chunked, sent, stop.Token);
        var store = new RevocationStore(PackageCrypto.ExportPublicKey(_root), _dir);

        var result = await Task.Run(() => store.RefreshFromUrl($"http://127.0.0.1:{port}/revocations.json", TimeSpan.FromSeconds(30)));

        await stop.CancelAsync();
        listener.Stop();
        await server;
        result.Should().Be(oversized ? RevocationRefresh.Failed : RevocationRefresh.Applied);
        Refusal(store).Should().Be(oversized ? null : "publisher revoked");
        // Refusing the list once it is all in memory would pass the checks above, so this shows it was never all read. The
        // gap allows for what the sockets hold.
        if (oversized) Interlocked.Read(ref sent[0]).Should().BeLessThan(Oversized / 2);
    }

    private const int Oversized = 16 * RevocationList.MaxBytes;

    private static async Task Serve(TcpListener listener, byte[] json, byte[] sig, bool chunked, long[] sent, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(stop);
                var stream = client.GetStream();
                var buffer = new byte[4096];
                var request = "";
                while (!request.Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer, stop);
                    if (read == 0) break;
                    request += Encoding.ASCII.GetString(buffer, 0, read);
                }
                var body = request.Contains(".sig ", StringComparison.Ordinal) ? sig : json;
                // Chunked says no length up front, so only counting what arrives can stop it.
                var head = chunked ? "Transfer-Encoding: chunked" : $"Content-Length: {body.Length}";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\n{head}\r\nConnection: close\r\n\r\n"), stop);
                if (chunked) await stream.WriteAsync(Encoding.ASCII.GetBytes($"{body.Length:x}\r\n"), stop);
                for (var at = 0; at < body.Length; at += 65536)
                {
                    var part = body.AsMemory(at, Math.Min(65536, body.Length - at));
                    await stream.WriteAsync(part, stop);
                    Interlocked.Add(ref sent[0], part.Length);
                }
                if (chunked) await stream.WriteAsync("\r\n0\r\n\r\n"u8.ToArray(), stop);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The client hangs up on an oversized answer, and the test stops the listener.
            }
        }
    }

    [Fact]
    public void The_packer_won_t_sign_a_list_too_large_to_fetch()
    {
        PackageSigner.RevocationListProblems(Encoding.UTF8.GetBytes(Good)).Should().BeEmpty();
        PackageSigner.RevocationListProblems(Encoding.UTF8.GetBytes(Good + new string(' ', RevocationList.MaxBytes)))
            .Should().ContainSingle().Which.Should().Contain("reads no more than");
    }

    // ── Ids revocation can match ──────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("acme.tools", "marketplace", null)]
    [InlineData("", "marketplace", "publisher.json has no valid publisherId")]
    [InlineData("  ", "marketplace", "publisher.json has no valid publisherId")]
    [InlineData(" acme.tools", "marketplace", "publisher.json has no valid publisherId")]
    [InlineData("acme.tools", "", "intermediate.json has no valid intermediateId")]
    [InlineData("acme.tools", "Market place", "intermediate.json has no valid intermediateId")]
    public void A_correctly_signed_record_needs_an_id_revocation_can_match(string publisherId, string intermediateId, string? error)
    {
        using var intermediate = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var publisher = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pkg = Path.Combine(_dir, "pkg");
        Directory.CreateDirectory(pkg);
        File.WriteAllBytes(Path.Combine(pkg, "a.dll"), [1]);
        Write("intermediate", JsonSerializer.SerializeToUtf8Bytes(new IntermediateRecord
            { IntermediateId = intermediateId, DisplayName = "M", PublicKey = PackageCrypto.ExportPublicKey(intermediate) },
            AddinJsonContext.Default.IntermediateRecord), _root);
        Write("publisher", JsonSerializer.SerializeToUtf8Bytes(new PublisherRecord
            { PublisherId = publisherId, DisplayName = "P", IntermediateId = intermediateId, PublicKey = PackageCrypto.ExportPublicKey(publisher) },
            AddinJsonContext.Default.PublisherRecord), intermediate);
        Write("addin", JsonSerializer.SerializeToUtf8Bytes(new AddinManifest
            { Id = "x", Entry = "a.dll", PublisherId = publisherId, Files = [new AddinFileHash { Path = "a.dll", Sha256 = PackageCrypto.Sha256Hex([1]) }] },
            AddinJsonContext.Default.AddinManifest), publisher);

        var result = PackageVerification.Verify(pkg, PackageCrypto.ExportPublicKey(_root));

        result.IsVerified.Should().Be(error is null, result.Error ?? "");
        result.Error.Should().Be(error);

        void Write(string name, byte[] json, ECDsa key)
        {
            File.WriteAllBytes(Path.Combine(pkg, name + ".json"), json);
            File.WriteAllText(Path.Combine(pkg, name + ".sig"), PackageCrypto.Sign(key, json));
        }
    }
}
