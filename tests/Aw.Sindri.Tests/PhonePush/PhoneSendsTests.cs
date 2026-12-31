using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Features.PhonePush;
using Aw.Sindri.Features.RemoteAccess;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.PhonePush;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>What waits goes to each live phone that gave an address, once per address, and a send never holds the look up.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneSendsTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakePairedDeviceStore _store;
    private readonly FakePhonePush _push = new();
    private readonly RemoteConnections _connections = new();
    private readonly PhoneSends _sends;
    private int _paired;

    public PhoneSendsTests()
    {
        _store = new FakePairedDeviceStore(_clock);
        _sends = new PhoneSends(_store, _push, _clock, _connections, new Infrastructure.Text.RedactingScrubber(Aw.Redaction.Redactor.Default), NullLogger<PhoneSends>.Instance);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _sends.Dispose();

    [Fact]
    public async Task Each_address_gets_the_count_of_all_that_waits_once()
    {
        _ = await Phone("aaaa");
        _ = await Phone("aaaa");   // the same phone paired again
        _ = await Phone("bbbb");

        await Tell(total: 5);

        Assert.Equal(["aaaa", "bbbb"], _push.Sent.Select(static s => s.Address.DeviceToken).Order(StringComparer.Ordinal));
        var install = (await _store.InstallKey(Cancel)).Value;
        Assert.All(_push.Sent, s => Assert.Equal(new PushNote(5, install), s.Note));
    }

    [Fact]
    public async Task A_phone_unused_for_30_days_gets_nothing()
    {
        _ = await Phone("aaaa");
        _clock.Advance(RemoteSecrets.DeviceIdle);

        await Tell(total: 1);

        Assert.Empty(_push.Events);
    }

    [Fact]
    public async Task Nothing_is_sent_while_remote_access_is_off()
    {
        _ = await Phone("aaaa");
        _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);

        await Tell(total: 1);

        Assert.Empty(_push.Events);
    }

    [Fact]
    public async Task A_newer_count_cancels_the_older_send_and_goes_after_it()
    {
        _ = await Phone("aaaa");
        _push.HoldsNext = true;
        await _sends.Tell(Batch(total: 1), Cancel);   // returns although the send is open

        await Tell(total: 2);

        Assert.Equal(["send 1", "cancelled 1", "send 2"], _push.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_open_send_ends_when_the_phone_is_revoked_or_remote_access_goes_off(bool revoke)
    {
        var phone = await Phone("aaaa");
        _push.HoldsNext = true;
        await _sends.Tell(Batch(total: 1), Cancel);

        if (revoke)
        {
            _ = await _store.Revoke(phone, "human:cli", Cancel);
        }
        else
        {
            _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);
        }

        await _sends.Refresh(Cancel);

        Assert.Equal(["send 1", "cancelled 1"], _push.Events);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData(-1, "aaaa")]   // the phone gave it again after Apple's time
    public async Task A_gone_address_is_forgotten_unless_it_is_newer_than_Apples_time(int? minutes, string left)
    {
        _ = await Phone("aaaa");
        _push.Forgotten(new PushAddress("aaaa", PushEnvironment.Sandbox), minutes is { } after ? _clock.GetUtcNow() + TimeSpan.FromMinutes(after) : null);

        await Tell(total: 1);

        Assert.Equal(left, string.Join(' ', (await _store.PushTargets(Cancel)).Value.Select(static t => t.Address.DeviceToken)));
    }

    [Fact]
    public async Task An_off_ends_the_open_send_before_its_record_and_holds_when_the_record_fails()
    {
        _ = await Phone("aaaa");
        _push.HoldsNext = true;
        await _sends.Tell(Batch(total: 1), Cancel);
        string[] atTheRecord = [];
        _store.Writing = () => atTheRecord = [.. _push.Events];
        _store.FailsToWrite = SindriErrors.RemoteOff.With("the ledger is locked");
        using var access = new RemoteSwitch(_store, new FakeRemoteListener(), _connections, _sends);

        var off = await access.Off("human:cli");
        await Tell(total: 2);

        Assert.True(off.IsError);
        Assert.Equal(["send 1", "cancelled 1"], atTheRecord);
        Assert.Equal(["send 1", "cancelled 1"], _push.Events);
    }

    [Fact]
    public async Task A_recorded_on_after_a_failed_off_sends_again()
    {
        _ = await Phone("aaaa");
        using var access = new RemoteSwitch(_store, new FakeRemoteListener(), _connections, _sends);
        _store.FailsToWrite = SindriErrors.RemoteOff.With("the ledger is locked");
        _ = await access.Off("human:cli");
        _store.FailsToWrite = null;

        var on = await access.On("human:cli", Cancel);
        await Tell(total: 1);

        Assert.True(on.IsSuccess);
        Assert.Equal(["send 1"], _push.Events);
    }

    [Fact]
    public async Task What_was_answered_does_not_come_back_with_a_partial_total()
    {
        _ = await Phone("aaaa");
        await Tell(total: 5);
        await _sends.Still(1, Cancel);

        await _sends.Tell(Batch(total: 2) with { Partial = true }, Cancel);
        await _sends.Settled();

        Assert.Equal([5, 2], _push.Sent.Where(static s => s.Note.Category != PushCategory.WidgetRefresh).Select(static s => s.Note.Waiting));
    }

    [Fact]
    public async Task A_send_that_breaks_does_not_stop_the_next_one()
    {
        _ = await Phone("aaaa");
        _push.ThrowsNext = true;

        await Tell(total: 1);
        await Tell(total: 2);

        Assert.Equal(["send 1", "send 2"], _push.Events);
        Assert.Equal(2, Assert.Single(_push.Sent).Note.Waiting);
    }

    [Fact]
    public async Task Dispose_ends_the_open_sends_and_can_be_called_again()
    {
        _ = await Phone("aaaa");
        _push.HoldsNext = true;
        await _sends.Tell(Batch(total: 1), Cancel);
        var open = _sends.Settled();

        _sends.Dispose();
        _sends.Dispose();
        await open;

        Assert.Equal(["send 1", "cancelled 1"], _push.Events);
    }

    [Fact]
    public async Task A_total_that_misses_the_asking_agents_does_not_lower_the_count_on_the_phone()
    {
        _ = await Phone("aaaa");
        await Tell(total: 5);

        await _sends.Tell(Batch(total: 2) with { Partial = true }, Cancel);
        await _sends.Settled();
        await Tell(total: 3);

        Assert.Equal([5, 5, 3], _push.Sent.Select(static s => s.Note.Waiting));
    }

    [Fact]
    public async Task A_look_drops_what_is_kept_about_a_phone_past_its_30_days()
    {
        _ = await Phone("aaaa");
        _clock.Advance(RemoteSecrets.DeviceIdle);

        await Tell(total: 1);

        Assert.NotNull(_push.Kept);
        Assert.Empty(_push.Kept);
    }

    [Fact]
    public async Task Real_titles_survive_but_credentials_are_scrubbed_before_the_transport()
    {
        _ = await Phone("aaaa");
        var secret = new string('x', 32) + "123";
        var title = "Fix checkout Bearer " + secret;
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
            Assert.DoesNotContain(secret, sent.Note.Title, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, sent.Note.Summary, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Disabled_alerts_include_both_risk_levels_but_counts_still_refresh()
    {
        var phone = await Phone("aaaa");
        _ = await _store.SetPushAddress(phone, "aaaa", "sandbox", new PushCategoryChanges(false, false, false), Cancel);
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
        Assert.Equal(["aaaa", "bbbb"], _push.Sent.Select(static s => s.Address.DeviceToken));

        _clock.Advance(TimeSpan.FromSeconds(1));
        await _sends.Still(0, Cancel);
        await _sends.Settled();
        Assert.Equal(["aaaa", "bbbb", "aaaa"], _push.Sent.Select(static s => s.Address.DeviceToken));
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _sends.Still(0, Cancel);
        await _sends.Settled();
        Assert.Equal(["aaaa", "bbbb", "aaaa"], _push.Sent.Select(static s => s.Address.DeviceToken));
        Assert.All(_push.Sent, static s => Assert.Equal(PushCategory.WidgetRefresh, s.Note.Category));
    }

    [Fact]
    public void An_agent_cannot_claim_a_device_even_with_a_device_field()
    {
        var caller = A.Caller().Session().Build() with { RemoteDevice = DeviceId.From("dev_" + new string('1', 32)) };
        Assert.Equal("SND-AUTH-002", PushCaller.Device(new FixedCallerContextAccessor(caller)).Error.Code);
    }

    private async Task<DeviceId> Phone(string token)
    {
        var number = (++_paired).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = await _store.Mint("code-" + number, RemoteSecrets.CodeLife, "human:cli", Cancel);
        var id = (await _store.Pair("code-" + number, "token-" + number, "phone " + number, Cancel)).Value.Device!.Id;
        _ = await _store.SetPushAddress(id, token, "sandbox", null, Cancel);
        return id;
    }

    private async Task Tell(int total)
    {
        await _sends.Tell(Batch(total), Cancel);
        await _sends.Settled();
    }

    private WaitingBatch Batch(int total) => new("waiting:test", 1, [], 1, "home/needs-you", _clock.GetUtcNow()) { Total = total };
}
