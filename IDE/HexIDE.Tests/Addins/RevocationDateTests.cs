using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HexIDE.AddinPacker;
using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A list dated in the future (#315 item 7). The newest list wins, so one dated 2099 and signed with a stolen root key would
/// hold off every genuine list until then.
/// </summary>
public sealed class RevocationDateTests : IDisposable
{
    private static readonly DateTimeOffset Built = new(2026, 12, 13, 22, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Today = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FarAhead = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Reset = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ECDsa _root = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string _dir = Directory.CreateTempSubdirectory("hexide-revdates-").FullName;
    private DateTimeOffset _clock = Today;
    private FetchedList? _served;
    private string? _sentValidator;

    public void Dispose()
    {
        _root.Dispose();
        Directory.Delete(_dir, true);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_list_is_accepted_up_to_a_day_ahead(int secondsOver, bool accepted)
    {
        var store = Store();
        Check(store, Today.AddMinutes(-1), "good").Should().Be(RevocationRefresh.Applied);

        var result = Check(store, Today.AddHours(24).AddSeconds(secondsOver), "good", "worse");

        result.Should().Be(accepted ? RevocationRefresh.Applied : RevocationRefresh.Failed);
        store.Checks.LastAttemptFailed.Should().Be(!accepted);
        Revoked(store, "good").Should().BeTrue();
        Revoked(store, "worse").Should().Be(accepted);
    }

    [Fact]
    public void A_false_list_dated_years_ahead_never_holds_off_the_next_genuine_one()
    {
        var store = Store();
        Check(store, Today, "good").Should().Be(RevocationRefresh.Applied);

        Check(store, FarAhead).Should().Be(RevocationRefresh.Failed);
        Check(store, FarAhead).Should().Be(RevocationRefresh.Failed, "a kept validator would turn this into 'not modified'");
        Revoked(store, "good").Should().BeTrue("the false list revokes nothing");
        Revoked(Store(), "good").Should().BeTrue("and it was never cached");

        Check(store, Today.AddHours(1), "good", "worse").Should().Be(RevocationRefresh.Applied);
        Revoked(store, "worse").Should().BeTrue();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_clock_from_before_the_build_is_replaced_by_the_built_in_lists_time(int secondsOver, bool accepted)
    {
        _clock = Reset;
        var store = Store();

        Check(store, Built.AddHours(24).AddSeconds(secondsOver), "worse").Should()
            .Be(accepted ? RevocationRefresh.Applied : RevocationRefresh.Failed);

        Revoked(store, "worse").Should().Be(accepted);
    }

    // The clock was ahead when the held list was fetched, and has been put right.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_held_list_dated_ahead_keeps_revoking_until_a_genuine_one_replaces_it(bool restarted)
    {
        _clock = FarAhead;
        var store = Store();
        Check(store, FarAhead, "good").Should().Be(RevocationRefresh.Applied);
        _clock = Today;
        if (restarted) store = Store();
        Revoked(store, "good").Should().BeTrue();

        Check(store, Built.AddDays(-1), "worse").Should().Be(RevocationRefresh.Failed, "never one older than the built-in list");
        Revoked(store, "good").Should().BeTrue();

        Check(store, Today, "good", "worse").Should().Be(RevocationRefresh.Applied);
        _sentValidator.Should().BeNull("'not modified' about a list dated ahead would read as a working check");
        Revoked(store, "worse").Should().BeTrue();
        Revoked(Store(), "worse").Should().BeTrue("the genuine list replaced it in the cache too");
    }

    [Fact]
    public void A_held_list_dated_ahead_gives_way_to_the_built_in_list_served_again()
    {
        _clock = FarAhead;
        var store = Store();
        Check(store, FarAhead).Should().Be(RevocationRefresh.Applied);
        _clock = Today;

        Check(store, Built, "built-in").Should().Be(RevocationRefresh.Applied);

        store.ActiveIssuedUtc.Should().Be(Text(Built));
        Revoked(store, "built-in").Should().BeTrue();
    }

    // A clock earlier than the build is wrong, so it can't show that the held list is dated ahead.
    [Fact]
    public void A_reset_clock_never_trades_a_newer_list_for_an_older_genuine_one()
    {
        var store = Store();
        Check(store, Today, "good", "worse").Should().Be(RevocationRefresh.Applied);
        _clock = Reset;

        foreach (var held in new[] { store, Store() })
        {
            Check(held, Built.AddHours(10), "good").Should().Be(RevocationRefresh.Failed);
            Revoked(held, "worse").Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(23, 0)]
    [InlineData(25, 1)]
    public void The_packer_signs_no_list_dated_more_than_a_day_ahead(int hours, int exitCode)
    {
        var trust = Path.Combine(_dir, "trust");
        PackageSigner.GenerateDevTrust(trust);
        var input = Path.Combine(_dir, "input.json");
        File.WriteAllText(input, Json(DateTimeOffset.UtcNow.AddHours(hours), "good"));

        var result = RevocationVerificationTests.Packer("sign-revocations", "--in", input, "--root-key", Path.Combine(trust, "root.key"),
            "--out", Path.Combine(_dir, "signed"));

        result.ExitCode.Should().Be(exitCode, result.Message);
        if (exitCode != 0) result.Message.Should().Contain("is not signed").And.Contain("this computer's clock");
    }

    [Fact]
    public void Verify_revocations_fails_a_signed_list_dated_years_ahead()
    {
        var bytes = Encoding.UTF8.GetBytes(Json(FarAhead));
        File.WriteAllBytes(Path.Combine(_dir, "list.json"), bytes);
        File.WriteAllText(Path.Combine(_dir, "list.sig"), PackageCrypto.Sign(_root, bytes));
        File.WriteAllText(Path.Combine(_dir, "root.pub"), PackageCrypto.ExportPublicKey(_root));

        var result = RevocationVerificationTests.Packer("verify-revocations", "--json", Path.Combine(_dir, "list.json"),
            "--sig", Path.Combine(_dir, "list.sig"), "--root", Path.Combine(_dir, "root.pub"));

        result.ExitCode.Should().Be(2, result.Message);
        result.Message.Should().Contain("would refuse it");
    }

    private RevocationStore Store() =>
        new(PackageCrypto.ExportPublicKey(_root), _dir, (_, _, validator) =>
        {
            _sentValidator = validator;
            return validator is not null && validator == _served!.Validator ? null : _served;
        }, () => Signed(Built, "built-in")) { Clock = () => _clock };

    private RevocationRefresh Check(RevocationStore store, DateTimeOffset issued, params string[] publishers)
    {
        var (json, signature) = Signed(issued, publishers);
        _served = new FetchedList(json!, signature!, "\"" + issued.UtcTicks + "\"");
        return store.RefreshFromUrl("u", TimeSpan.FromSeconds(1));
    }

    private (byte[]? Json, string? Signature) Signed(DateTimeOffset issued, params string[] publishers)
    {
        var bytes = Encoding.UTF8.GetBytes(Json(issued, publishers));
        return (bytes, PackageCrypto.Sign(_root, bytes));
    }

    private static string Json(DateTimeOffset issued, params string[] publishers) => JsonSerializer.Serialize(new RevocationList
    {
        IssuedUtc = Text(issued), Revoked = new RevokedSets { PublisherIds = publishers },
    }, RevocationJsonContext.Default.RevocationList);

    private static string Text(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static bool Revoked(RevocationStore store, string publisher) =>
        store.IsRevoked("hash", publisher, "inter", isFirstParty: false, null, null) is not null;
}
