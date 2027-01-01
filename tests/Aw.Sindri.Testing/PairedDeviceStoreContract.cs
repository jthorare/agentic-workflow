using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>
/// The pairing and revoke rules every <see cref="IPairedDeviceStore"/> honours (boards PR 13; model specs/tla/RemotePairing), run against the fake and the SQLite store:
/// a code pairs one device, wrong codes change nothing, it expires, a new code retires the old one, and a revoked device stays found but not live.
/// </summary>
public abstract partial class PairedDeviceStoreContract
{
    private const string Owner = "human:cli";
    private static readonly TimeSpan _life = TimeSpan.FromMinutes(5);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The store under test, on an empty ledger.</summary>
    /// <returns>The store.</returns>
    protected abstract IPairedDeviceStore Create();

    /// <summary>Moves the clock the store stamps rows with.</summary>
    /// <param name="by">How far.</param>
    protected abstract void Advance(TimeSpan by);

    [Fact]
    public async Task The_install_key_is_32_hex_characters_and_the_same_on_every_read()
    {
        var store = Create();

        var first = (await store.InstallKey(Token)).Value;
        var again = (await store.InstallKey(Token)).Value;

        Expect.Equal(32, first.Length);
        Expect.True(first.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')));
        Expect.Equal(first, again);
    }

    [Fact]
    public async Task Remote_access_is_off_until_it_is_turned_on_and_remembers_who_changed_it()
    {
        var store = Create();
        Expect.Equal(RemoteState.Default, (await store.State(Token)).Value);

        _ = await store.SetEnabled(enabled: true, Owner, Token);
        var on = (await store.State(Token)).Value;
        _ = await store.SetEnabled(enabled: false, "human:ui", Token);
        var off = (await store.State(Token)).Value;

        Expect.Equal((true, Owner), (on.Enabled, on.ChangedBy));
        Expect.Equal((false, "human:ui"), (off.Enabled, off.ChangedBy));
        Expect.True(off.ChangedAt is not null);
    }

    [Fact]
    public async Task The_minted_code_pairs_a_device_that_is_found_by_its_token_hash()
    {
        var store = Create();
        var minted = (await store.Mint("code-1", _life, "session:launch:LCH-1", Token)).Value;

        var attempt = (await store.Pair("code-1", "token-1", "phone", Token)).Value;
        var found = (await store.FindByToken("token-1", Token)).Value;

        Expect.True(attempt.Device is not null);
        Expect.Equal(attempt.Device, found);
        Expect.Equal(("phone", true), (found?.Name, found?.RevokedAt is null));
        Expect.Equal("session:launch:LCH-1", found?.PairedBy);   // the list shows who let the device in
        Expect.Equal(found?.PairedAt + RemoteSecrets.DeviceIdle, found?.ExpiresAt);
        Expect.True(minted.ExpiresAt > found?.PairedAt);
        Expect.Equal(attempt.Device, (await store.Devices(Token)).Value.Single());
        Expect.True(found is not null && (await store.IsLive(found.Id, Token)).Value);
        Expect.True((await store.FindByToken("token-2", Token)).Value is null);
    }

    [Fact]
    public async Task A_code_pairs_one_device_only()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        _ = await store.Pair("code-1", "token-1", "phone", Token);

        var again = (await store.Pair("code-1", "token-2", "laptop", Token)).Value;

        Expect.True(again.Device is null);
        Expect.Equal(1, (await store.Devices(Token)).Value.Count);
        Expect.True((await store.FindByToken("token-2", Token)).Value is null);
    }

    [Fact]
    public async Task Many_attempts_with_the_same_code_at_once_pair_exactly_one_device()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () => (await store.Pair("code-1", "token-" + i.ToString(CultureInfo.InvariantCulture), "device " + i.ToString(CultureInfo.InvariantCulture), Token)).Value, Token)));

        Expect.Equal(1, attempts.Count(static a => a.Device is not null));
        Expect.Equal(1, (await store.Devices(Token)).Value.Count);
    }

    [Fact]
    public async Task Wrong_codes_however_many_never_stop_the_right_code_from_pairing()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);

        for (var attempt = 0; attempt < 25; attempt++)
        {
            Expect.True((await store.Pair("wrong-" + attempt.ToString(CultureInfo.InvariantCulture), "token-x", "x", Token)).Value.Device is null);
        }

        var right = (await store.Pair("code-1", "token-1", "phone", Token)).Value;

        Expect.True(right.Device is not null);   // why: a lockout would let any local process block the owner; 128 bits and 5 minutes need none
        Expect.Equal(1, (await store.Devices(Token)).Value.Count);
    }

    [Fact]
    public async Task A_device_unused_for_30_days_is_no_longer_live_and_a_use_moves_the_30_days()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        var device = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        Advance(TimeSpan.FromDays(29));
        _ = await store.Touch(device.Id, Token);
        Advance(TimeSpan.FromDays(29));
        var used = (await store.IsLive(device.Id, Token)).Value;
        Advance(TimeSpan.FromDays(1));

        var idle = (await store.IsLive(device.Id, Token)).Value;
        _ = await store.Touch(device.Id, Token);   // a touch after the pairing ran out changes nothing
        var row = (await store.FindByToken("token-1", Token)).Value;

        Expect.True(used);
        Expect.True(!idle);
        Expect.Equal(device.PairedAt + TimeSpan.FromDays(29), row?.LastSeenAt);
        Expect.True(row?.RevokedAt is null);   // run out, not revoked: 'sindri remote status' tells the two apart
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_code_made_before_an_off_or_a_revoke_no_longer_pairs(bool byRevoke)
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        var first = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device!;
        _ = await store.Mint("code-2", _life, Owner, Token);

        if (byRevoke)
        {
            _ = await store.Revoke(first.Id, Owner, Token);
        }
        else
        {
            _ = await store.SetEnabled(enabled: false, Owner, Token);
            _ = await store.SetEnabled(enabled: true, Owner, Token);
        }

        Expect.True((await store.Pair("code-2", "token-2", "laptop", Token)).Value.Device is null);
    }

    [Fact]
    public async Task Revoking_a_revoked_device_again_ends_an_unused_code()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        var first = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device!;
        _ = await store.Revoke(first.Id, Owner, Token);
        _ = await store.Mint("code-2", _life, Owner, Token);

        _ = await store.Revoke(first.Id, Owner, Token);

        Expect.True((await store.Pair("code-2", "token-2", "laptop", Token)).Value.Device is null);
    }

    [Fact]
    public async Task A_code_stops_pairing_when_its_life_is_over()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        Advance(_life);

        var late = (await store.Pair("code-1", "token-1", "phone", Token)).Value;

        Expect.True(late.Device is null);
    }

    [Fact]
    public async Task Asking_whether_a_code_pairs_reads_the_same_rule_and_uses_nothing_up()
    {
        var store = Create();
        Expect.True(!(await store.Pairs("code-1", Token)).Value);
        _ = await store.Mint("code-1", _life, Owner, Token);
        _ = await store.Mint("code-2", _life, Owner, Token);

        Expect.True(!(await store.Pairs("code-1", Token)).Value);   // replaced
        Expect.True(!(await store.Pairs("wrong", Token)).Value);
        Expect.True((await store.Pairs("code-2", Token)).Value);
        Expect.True((await store.Pair("code-2", "token-2", "laptop", Token)).Value.Device is not null);
        Expect.True(!(await store.Pairs("code-2", Token)).Value);   // used
    }

    [Fact]
    public async Task A_new_code_retires_the_one_before_it()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        _ = await store.Mint("code-2", _life, Owner, Token);

        var old = (await store.Pair("code-1", "token-1", "phone", Token)).Value;
        var current = (await store.Pair("code-2", "token-2", "laptop", Token)).Value;

        Expect.True(old.Device is null);
        Expect.True(current.Device is not null);
    }

    [Fact]
    public async Task A_wrong_code_with_no_code_minted_changes_nothing()
    {
        var store = Create();

        var attempt = (await store.Pair("wrong-1", "token-x", "x", Token)).Value;

        Expect.True(attempt.Device is null);
    }

    [Fact]
    public async Task A_revoked_device_is_still_found_but_is_not_live_and_the_first_revoke_stands()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        var device = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        Advance(TimeSpan.FromMinutes(1));

        var revoked = (await store.Revoke(device.Id, Owner, Token)).Value;
        Advance(TimeSpan.FromMinutes(1));
        var again = (await store.Revoke(device.Id, "human:ui", Token)).Value;
        var found = (await store.FindByToken("token-1", Token)).Value;

        Expect.Equal((false, Owner), (revoked.RevokedAt is null, revoked.RevokedBy));
        Expect.Equal(revoked, again);
        Expect.Equal(revoked, found);
        Expect.True(!(await store.IsLive(device.Id, Token)).Value);
    }

    [Fact]
    public async Task Revoking_or_asking_about_an_unknown_device_names_it_missing()
    {
        var store = Create();
        var unknown = DeviceId.From("dev_" + new string('9', 32));

        var revoked = await store.Revoke(unknown, Owner, Token);

        Expect.Equal(SindriErrors.RemoteDeviceNotFound.Code, revoked.Error.Code);
        Expect.True(!(await store.IsLive(unknown, Token)).Value);
    }

    [Fact]
    public async Task A_touch_records_when_the_device_was_last_seen()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        var device = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        Advance(TimeSpan.FromMinutes(3));

        _ = await store.Touch(device.Id, Token);
        var seen = (await store.FindByToken("token-1", Token)).Value;

        Expect.Equal(device.PairedAt + TimeSpan.FromMinutes(3), seen?.LastSeenAt);
    }

    [Fact]
    public async Task A_touch_after_the_revoke_changes_nothing()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Owner, Token);
        var device = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        _ = await store.Revoke(device.Id, Owner, Token);
        Advance(TimeSpan.FromMinutes(3));

        _ = await store.Touch(device.Id, Token);
        var seen = (await store.Devices(Token)).Value.Single();

        Expect.True(seen.LastSeenAt is null);
        Expect.True(seen.RevokedAt is not null);
    }
}
