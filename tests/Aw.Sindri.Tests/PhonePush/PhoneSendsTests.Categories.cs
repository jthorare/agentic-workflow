using Aw.Sindri.Core;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.PhonePush;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.PhonePush;

public sealed partial class PhoneSendsTests
{
    [Fact]
    public async Task A_retry_stops_when_the_pairing_expires()
    {
        _ = await Phone("aaaa");
        _clock.Advance(RemoteSecrets.DeviceIdle - TimeSpan.FromSeconds(1));
        _push.HoldsNext = true;
        await _sends.Tell(Batch(1), Cancel);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await _sends.Settled().WaitAsync(Cancel);
        Assert.Equal(["send 1", "cancelled 1"], _push.Events);
    }

    [Fact]
    public async Task A_failed_read_does_not_lose_the_last_change_to_zero()
    {
        _ = await Phone("aaaa");
        await _sends.Still(1, Cancel);
        _clock.Advance(TimeSpan.FromMinutes(1));
        _store.FailsToReadState = SindriErrors.RemoteOff.With("unreadable");
        await _sends.Still(0, Cancel);
        _store.FailsToReadState = null;
        await _sends.Still(0, Cancel);
        await _sends.Settled();

        Assert.Equal([PushCategory.WidgetRefresh, PushCategory.WidgetRefresh], _push.Sent.Select(static s => s.Note.Category));
    }

    [Fact]
    public async Task Real_titles_survive_but_credentials_are_scrubbed_before_the_transport()
    {
        _ = await Phone("aaaa");
        var secret = new string('x', 32) + "123";
        var title = "Fix checkout Bearer " + secret + " Authorization: Bearer abc123";
        var summary = "Deploy " + "-----BEGIN OPENSSH " + "PRIVATE KEY-----\n" + secret + "\n-----END OPENSSH " + "PRIVATE KEY-----";
        var batch = Batch(1) with { CardTitle = title, Summary = summary, Target = "crd-1" };
        await _sends.Tell(batch, Cancel);
        await _sends.Tell(batch with { HighRisk = false }, Cancel);
        await _sends.TellPrReady("owner/repo", 15, title, summary, Cancel);
        await _sends.TellMateWaiting("ask-1", title, summary, Cancel);
        await _sends.Settled();

        Assert.Equal([PushCategory.NeedsYouHighRisk, PushCategory.NeedsYou, PushCategory.PrReady, PushCategory.MateUpdate], _push.Sent.Select(static s => s.Note.Category));
        Assert.All(_push.Sent, sent =>
        {
            Assert.StartsWith("Fix checkout", sent.Note.Title, StringComparison.Ordinal);
            Assert.StartsWith("Deploy", sent.Note.Summary, StringComparison.Ordinal);
            Assert.DoesNotContain("abc123", sent.Note.Title, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, sent.Note.Title, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, sent.Note.Summary, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Disabled_alerts_include_both_risk_levels_but_counts_still_refresh()
    {
        var phone = await Phone("aaaa");
        _ = await _store.SetPushAddress(phone, "aaaa", "sandbox", new PushCategoryChanges(NeedsYou: false, PrReady: false, MateUpdate: false), Cancel);
        await Tell(1);
        await _sends.Tell(Batch(1) with { HighRisk = false, Target = "crd-1" }, Cancel);
        await _sends.TellPrReady("owner/repo", 1, "Review me", "Requested", Cancel);
        await _sends.TellMateWaiting("ask-1", "Fix checkout", "Which store?", Cancel);
        await _sends.Still(1, Cancel);
        await _sends.Settled();
        Assert.Equal(PushCategory.WidgetRefresh, Assert.Single(_push.Sent).Note.Category);
    }

    [Fact]
    public async Task Each_phone_gets_one_refresh_per_minute_and_a_later_poll_flushes_the_fall_to_zero()
    {
        _ = await Phone("aaaa");
        await _sends.Still(2, Cancel);
        _clock.Advance(TimeSpan.FromSeconds(59));
        _ = await Phone("bbbb");
        await _sends.Still(0, Cancel);
        await _sends.Settled();
        Assert.Equal(["aaaa", "bbbb"], _push.Sent.Select(static s => s.Address.DeviceToken), StringComparer.Ordinal);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await _sends.Still(0, Cancel);
        await _sends.Settled();
        Assert.Equal(["aaaa", "bbbb", "aaaa"], _push.Sent.Select(static s => s.Address.DeviceToken), StringComparer.Ordinal);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _sends.Still(0, Cancel);
        await _sends.Settled();
        Assert.Equal(["aaaa", "bbbb", "aaaa"], _push.Sent.Select(static s => s.Address.DeviceToken), StringComparer.Ordinal);
        Assert.All(_push.Sent, static s => Assert.Equal(PushCategory.WidgetRefresh, s.Note.Category));
    }

    [Fact]
    public async Task An_agent_cannot_set_or_clear_an_address_even_with_a_device_field()
    {
        var id = await Phone("aaaa");
        var session = new FixedCallerContextAccessor(A.Caller().Session().Build() with { RemoteDevice = id });
        var set = new SetPushAddressService(_store, session, _sends, _push);
        var clear = new ClearPushAddressService(_store, session, _sends);

        var put = await set.Handle(new SetPushAddressRequest(new string('a', 64), "production"), Cancel);
        var delete = await clear.Handle(new ClearPushAddressRequest(), Cancel);

        Assert.Equal("SND-AUTH-002", put.Error.Code);
        Assert.Equal("SND-AUTH-002", delete.Error.Code);
        Assert.Equal("aaaa", Assert.Single((await _store.PushTargets(Cancel)).Value).Address.DeviceToken);
    }
}
