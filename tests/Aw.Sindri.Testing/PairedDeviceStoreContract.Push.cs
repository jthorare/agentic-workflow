using Aw.Sindri.Core.Remote;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>The address for Apple's notifications: a device stores and forgets its own, and a revoke forgets it.</summary>
public abstract partial class PairedDeviceStoreContract
{
    [Fact]
    public async Task An_Apple_invalidation_drops_the_token_and_keeps_only_a_warning_until_registration()
    {
        var store = Create();
        var phone = await PairOne(store, "1");
        _ = await store.SetPushAddress(phone, "a1b2", "sandbox", categories: null, Token);
        _ = await store.ForgetGonePushAddress("a1b2", goneSince: null, Token);
        Expect.True((await store.Devices(Token)).Value.Single().PushExpired);
        Expect.Equal(0, (await store.PushTargets(Token)).Value.Count);
        _ = await store.SetPushAddress(phone, "c3d4", "sandbox", categories: null, Token);
        Expect.True(!(await store.Devices(Token)).Value.Single().PushExpired);
    }

    [Fact]
    public async Task A_device_gets_notifications_from_when_it_gives_an_address_until_it_forgets_it()
    {
        var store = Create();
        var (phone, laptop) = (await PairOne(store, "1"), await PairOne(store, "2"));

        var set = (await store.SetPushAddress(phone, "a1b2", "sandbox", categories: null, Token)).Value;
        var on = await Notified(store);
        var forgot = (await store.ForgetPushAddress(phone, Token)).Value;

        Expect.True(set && forgot);
        Expect.Equal(phone.Value, on);
        Expect.Equal(string.Empty, await Notified(store));
        Expect.True(phone != laptop);
    }

    [Fact]
    public async Task Revoke_forgets_the_address_and_a_revoked_device_stores_none()
    {
        var store = Create();
        var phone = await PairOne(store, "1");
        _ = await store.SetPushAddress(phone, "a1b2", "production", categories: null, Token);

        var revoked = (await store.Revoke(phone, Owner, Token)).Value;
        var late = (await store.SetPushAddress(phone, "c3d4", "production", categories: null, Token)).Value;

        Expect.True(!revoked.Notifications);
        Expect.True(!late);
        Expect.Equal(string.Empty, await Notified(store));
    }

    [Fact]
    public async Task The_devices_with_an_address_are_listed_the_address_given_last_first()
    {
        var store = Create();
        var (phone, laptop, tablet) = (await PairOne(store, "1"), await PairOne(store, "2"), await PairOne(store, "3"));
        _ = await store.SetPushAddress(laptop, "c3d4", "production", categories: null, Token);
        Advance(TimeSpan.FromMinutes(1));
        _ = await store.SetPushAddress(phone, "a1b2", "sandbox", categories: null, Token);
        _ = await store.SetPushAddress(tablet, "e5f6", "sandbox", categories: null, Token);
        _ = await store.Revoke(tablet, Owner, Token);

        var targets = (await store.PushTargets(Token)).Value;

        Expect.Equal(
            phone.Value + " a1b2 Sandbox|" + laptop.Value + " c3d4 Production",
            string.Join('|', targets.Select(static t => $"{t.Device.Id.Value} {t.Address.DeviceToken} {t.Address.Environment}")));
    }

    [Theory]
    [InlineData(-1, true)]    // the phone gave the address after Apple found the old one dead
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(null, false)]  // Apple didn't say when
    public async Task A_dead_address_is_forgotten_unless_it_was_given_after_Apples_time(int? minutes, bool stays)
    {
        var store = Create();
        var (phone, laptop) = (await PairOne(store, "1"), await PairOne(store, "2"));
        _ = await store.SetPushAddress(laptop, "c3d4", "production", categories: null, Token);
        _ = await store.SetPushAddress(phone, "a1b2", "production", categories: null, Token);
        var given = (await store.PushTargets(Token)).Value[0].Device.PairedAt;

        var forgot = await store.ForgetGonePushAddress("a1b2", minutes is { } after ? given + TimeSpan.FromMinutes(after) : null, Token);

        Expect.True(forgot.IsSuccess);
        var left = (await store.PushTargets(Token)).Value.Select(static t => t.Address.DeviceToken).Order(StringComparer.Ordinal);
        Expect.Equal(stays ? "a1b2 c3d4" : "c3d4", string.Join(' ', left));
    }

    [Fact]
    public async Task An_unknown_device_stores_no_address()
    {
        var store = Create();

        var set = (await store.SetPushAddress(DeviceId.From("dev_" + new string('9', 32)), "a1b2", "sandbox", categories: null, Token)).Value;

        Expect.True(!set);
    }

    private static async Task<DeviceId> PairOne(IPairedDeviceStore store, string number)
    {
        _ = await store.Mint("code-" + number, _life, Owner, Token);
        return (await store.Pair("code-" + number, "token-" + number, "device " + number, Token)).Value.Device?.Id ?? throw new InvalidOperationException("the code didn't pair");
    }

    // The ids of the devices that get notifications.
    private static async Task<string> Notified(IPairedDeviceStore store) =>
        string.Join(' ', (await store.Devices(Token)).Value.Where(static d => d.Notifications).Select(static d => d.Id.Value));
}
