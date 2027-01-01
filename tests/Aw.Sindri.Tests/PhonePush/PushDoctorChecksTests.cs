using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Infrastructure.PhonePush;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>Doctor's 'remote:push' line: off, on, or why a note would not get through.</summary>
[Lane(TestLane.Integration)]
public sealed class PushDoctorChecksTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));

    private readonly FakePairedDeviceStore _store;

    public PushDoctorChecksTests()
    {
        _store = new FakePairedDeviceStore(_clock);
    }

    private async Task<DoctorCheck> Row(PushFolder folder) => Assert.Single(await new PushDoctorChecks(folder.Keys, folder.Refusal, _store, _clock).Run(Cancel));

    private async Task PairPhone(string? environment)
    {
        _ = await _store.Mint("code", TimeSpan.FromMinutes(5), "owner", Cancel);
        var phone = (await _store.Pair("code", "hash", "phone", Cancel)).Value.Device!;
        if (environment is not null)
        {
            _ = await _store.SetPushAddress(phone.Id, "a1b2", environment, categories: null, Cancel);
        }
    }

    [Fact]
    public async Task An_invalidated_registration_is_reported_even_if_another_phone_still_receives_pushes()
    {
        using var folder = new PushFolder();
        await PairPhone("production");
        var first = Assert.Single((await _store.Devices(Cancel)).Value);
        _ = await _store.Mint("code2", TimeSpan.FromMinutes(5), "owner", Cancel);
        var other = (await _store.Pair("code2", "hash2", "another", Cancel)).Value.Device!;
        _ = await _store.SetPushAddress(other.Id, "c3d4", "production", categories: null, Cancel);
        _ = await _store.ForgetGonePushAddress("a1b2", goneSince: null, Cancel);
        var invalid = await Row(folder);

        Assert.Equal(CheckState.Warn, invalid.State);
        Assert.Contains("Unregistered", invalid.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("a1b2", invalid.Detail, StringComparison.Ordinal);
        _ = await _store.SetPushAddress(first.Id, "1122", "production", categories: null, Cancel);
        Assert.Equal(CheckState.Ok, (await Row(folder)).State);
    }

    [Fact]
    public async Task Without_a_key_it_is_off_and_that_is_fine()
    {
        using var folder = new PushFolder(withKey: false);

        var row = await Row(folder);

        Assert.Equal(("remote:push", CheckState.Ok), (row.Name, row.State));
        Assert.StartsWith("off", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_a_key_it_is_on()
    {
        using var folder = new PushFolder();
        await PairPhone("production");

        var row = await Row(folder);

        Assert.Equal(CheckState.Ok, row.State);
        Assert.StartsWith("on", row.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sandbox")]
    [InlineData("production")]
    public async Task It_names_Apples_service_for_the_addresses_it_has(string environment)
    {
        using var folder = new PushFolder();
        await PairPhone(environment);

        var row = await Row(folder);

        Assert.Contains("1 " + environment, row.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("a1b2", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_and_no_phone_with_an_address_warns()
    {
        using var folder = new PushFolder();
        await PairPhone(environment: null);

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("no paired phone has given an address", row.Detail, StringComparison.Ordinal);
        Assert.Contains("Notifications", row.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_remote_access_off_it_says_that_nothing_is_sent()
    {
        using var folder = new PushFolder();
        _ = await _store.SetEnabled(enabled: false, "owner", Cancel);

        var row = await Row(folder);

        Assert.Contains("remote access is off", row.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("key.json")]
    [InlineData("AuthKey_KEY1234567.p8")]
    public async Task A_half_set_up_folder_warns_that_the_key_file_is_missing(string left)
    {
        using var folder = new PushFolder(withKey: false);
        folder.Write(left, "made up");

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("key.p8", row.Fix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("short", "TEAM123456")]
    [InlineData("KEY1234567", "<team id>")]
    [InlineData("key1234567", "TEAM123456")]
    public async Task An_id_that_Apple_cannot_have_given_warns_before_any_send(string keyId, string teamId)
    {
        using var folder = new PushFolder();
        folder.Write("key.json", $$"""{"keyId":"{{keyId}}","teamId":"{{teamId}}","topic":"com.example.sindri"}""");

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("10 capital letters or digits", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_others_can_read_warns_with_the_fix()
    {
        using var folder = new PushFolder();
        folder.Mode(ApplePushKeys.KeyFile, UnixFileMode.UserRead | UnixFileMode.OtherRead);

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.StartsWith("chmod 600 ", row.Fix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("key.p8", "not a key")]
    [InlineData("key.json", "not json")]
    [InlineData("key.json", """{"keyId":"KEY1234567"}""")]
    public async Task A_file_that_does_not_read_warns(string name, string text)
    {
        using var folder = new PushFolder();
        folder.Write(name, text);

        Assert.Equal(CheckState.Warn, (await Row(folder)).State);
    }

    [Theory]
    [InlineData("Unreachable", "api.push.apple.com")]
    [InlineData("BadDeviceToken", "gives its address again")]
    [InlineData("BadTopic", "bundle id")]
    [InlineData("InvalidProviderToken", "keyId and teamId")]
    [InlineData("InvalidProviderToken", "revoked")]
    [InlineData("BadDeviceToken", "TestFlight")]
    [InlineData("Forbidden", "Apple developer account")]
    [InlineData("ServiceUnavailable", "nothing to change")]
    [InlineData("status-418", "look up")]
    public async Task The_fix_names_the_cause_of_the_reason(string reason, string cause)
    {
        using var folder = new PushFolder();
        folder.Refusal.Write(new PushAddress(new string('a', 64), PushEnvironment.Production), reason);

        var row = await Row(folder);

        Assert.Contains(cause, row.Fix, StringComparison.Ordinal);
        Assert.Equal(string.Equals(reason, "InvalidProviderToken", StringComparison.Ordinal), row.Fix?.Contains("keyId", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Only_the_refusals_of_addresses_that_are_kept_stay()
    {
        using var folder = new PushFolder();
        var kept = new PushAddress(new string('a', 64), PushEnvironment.Production);
        folder.Refusal.Write(kept, "BadTopic");
        folder.Refusal.Write(new PushAddress(new string('b', 64), PushEnvironment.Production), "Unreachable");

        folder.Refusal.Keep([kept]);

        Assert.Equal(["BadTopic"], folder.Refusal.Read());
    }

    [Fact]
    public async Task Apples_last_reason_is_shown()
    {
        using var folder = new PushFolder();
        var address = new string('a', 64);
        folder.Refusal.Write(new PushAddress(address, PushEnvironment.Production), "BadTopic");

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("BadTopic", row.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(address, row.ToString(), StringComparison.Ordinal);
    }
}
