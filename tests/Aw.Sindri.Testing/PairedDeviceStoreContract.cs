using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>
/// The pairing and revoke rules every <see cref="IPairedDeviceStore"/> honours (boards PR 13; model specs/tla/RemotePairing), run against the fake and the SQLite store:
/// a code pairs one device, three wrong codes burn it, it expires, a new code retires the old one, and a revoked device stays found but not live.
/// </summary>
public abstract class PairedDeviceStoreContract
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
        Expect.Equal(RemoteState.Off, (await store.State(Token)).Value);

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
        var minted = (await store.Mint("code-1", _life, Token)).Value;

        var attempt = (await store.Pair("code-1", "token-1", "phone", Token)).Value;
        var found = (await store.FindByToken("token-1", Token)).Value;

        Expect.True(attempt.Device is not null);
        Expect.Equal(attempt.Device, found);
        Expect.Equal(("phone", true, false), (found?.Name, found?.Live, attempt.Burned));
        Expect.True(minted.ExpiresAt > found?.PairedAt);
        Expect.Equal([attempt.Device], (await store.Devices(Token)).Value);
        Expect.True((await store.IsLive(found?.Id ?? default, Token)).Value);
        Expect.True((await store.FindByToken("token-2", Token)).Value is null);
    }

    [Fact]
    public async Task A_code_pairs_one_device_only()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Token);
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
        _ = await store.Mint("code-1", _life, Token);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () => (await store.Pair("code-1", $"token-{i}", $"device {i}", Token)).Value, Token)));

        Expect.Equal(1, attempts.Count(static a => a.Device is not null));
        Expect.Equal(1, (await store.Devices(Token)).Value.Count);
    }

    [Fact]
    public async Task Two_wrong_codes_leave_the_code_usable()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Token);

        var first = (await store.Pair("wrong-1", "token-x", "x", Token)).Value;
        var second = (await store.Pair("wrong-2", "token-x", "x", Token)).Value;
        var right = (await store.Pair("code-1", "token-1", "phone", Token)).Value;

        Expect.Equal((false, false), (first.Burned, second.Burned));
        Expect.True(first.Device is null && second.Device is null);
        Expect.True(right.Device is not null);
    }

    [Fact]
    public async Task The_third_wrong_code_burns_the_code_and_the_right_code_no_longer_pairs()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Token);
        _ = await store.Pair("wrong-1", "token-x", "x", Token);
        _ = await store.Pair("wrong-2", "token-x", "x", Token);

        var third = (await store.Pair("wrong-3", "token-x", "x", Token)).Value;
        var right = (await store.Pair("code-1", "token-1", "phone", Token)).Value;

        Expect.True(third.Burned);
        Expect.True(right.Device is null);
        Expect.Equal(0, (await store.Devices(Token)).Value.Count);
    }

    [Fact]
    public async Task A_code_stops_pairing_when_its_life_is_over()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Token);
        Advance(_life);

        var late = (await store.Pair("code-1", "token-1", "phone", Token)).Value;

        Expect.True(late.Device is null);
        Expect.True(!late.Burned);
    }

    [Fact]
    public async Task A_new_code_retires_the_one_before_it()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Token);
        _ = await store.Mint("code-2", _life, Token);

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

        Expect.True(attempt.Device is null && !attempt.Burned);
    }

    [Fact]
    public async Task A_revoked_device_is_still_found_but_is_not_live_and_the_first_revoke_stands()
    {
        var store = Create();
        _ = await store.Mint("code-1", _life, Token);
        var device = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        Advance(TimeSpan.FromMinutes(1));

        var revoked = (await store.Revoke(device.Id, Owner, Token)).Value;
        Advance(TimeSpan.FromMinutes(1));
        var again = (await store.Revoke(device.Id, "human:ui", Token)).Value;
        var found = (await store.FindByToken("token-1", Token)).Value;

        Expect.Equal((false, Owner), (revoked.Live, revoked.RevokedBy));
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
        _ = await store.Mint("code-1", _life, Token);
        var device = (await store.Pair("code-1", "token-1", "phone", Token)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        Advance(TimeSpan.FromMinutes(3));

        _ = await store.Touch(device.Id, Token);
        var seen = (await store.FindByToken("token-1", Token)).Value;

        Expect.Equal(device.PairedAt + TimeSpan.FromMinutes(3), seen?.LastSeenAt);
    }
}
