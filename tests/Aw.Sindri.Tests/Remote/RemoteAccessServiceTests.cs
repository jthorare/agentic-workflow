using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Workflow.Engine.Effects;
using Aw.Sindri.Features.RemoteAccess;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Notifications;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Notifications;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The remote access slices over the in-memory store (REQ-13, REQ-14, REQ-15): the owner turns it on and off, mints a code and revokes; a device pairs with
/// the code; a paired device is refused every owner step before anything is touched.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RemoteAccessServiceTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakePairedDeviceStore _store;
    private readonly FakeRemoteListener _listener = new() { Port = 7494, SshTarget = "owner@box" };
    private readonly RemoteConnections _connections = new();
    private readonly SequentialRemoteEntropy _entropy = new();

    public RemoteAccessServiceTests()
    {
        _store = new FakePairedDeviceStore(_clock);
    }

    private readonly InMemoryDeskNotices _notices = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FixedCallerContextAccessor Owner => new(A.Caller().AtTerminal().Client(ClientLabel.Cli).Build());

    private static FixedCallerContextAccessor Session => new(A.Caller().Session().Build() with { HoldsHomeToken = true });

    private static FixedCallerContextAccessor Mate => new(A.Caller().Build() with { IsMate = true, HoldsHomeToken = true });

    private static FixedCallerContextAccessor Device(DeviceId? id = null) => new(CallerContext.Remote(id ?? DeviceId.From("dev_" + new string('7', 32)), new SequentialIdGenerator()));

    private RemoteSwitch Switch => new(_store, _listener, _connections);

    private PairedNotice Notice => new(_store, _notices);

    private readonly FakeSleepPlanner _sleep = new();

    private RemoteStatusReader Reader => new(_store, _listener, new SetupSources.FixedBuildStamps(), _connections, new RemoteWrongCodes(), _sleep);

    [Fact]
    public async Task The_status_says_what_sleep_does_only_while_the_port_is_open()
    {
        _sleep.Answer = SleepPlan.OnBattery;
        _ = await _listener.Close(Cancel);
        Assert.Null((await Reader.Read(Cancel)).Value.Sleep);

        _ = await _listener.Open(Cancel);
        Assert.Equal("on-battery", (await Reader.Read(Cancel)).Value.Sleep);

        _sleep.Answer = SleepPlan.KeptAwake;
        Assert.Equal("kept-awake", (await Reader.Read(Cancel)).Value.Sleep);

        _sleep.Holding = false;
        Assert.Equal("not-held", (await Reader.Read(Cancel)).Value.Sleep);
    }

    [Fact]
    public async Task Remote_access_is_on_until_a_person_turns_it_off_and_status_says_why_a_port_is_closed()
    {
        _listener.FailsToOpen = "another program holds 127.0.0.1:7494";
        _ = await _listener.Open(Cancel);

        var status = (await new GetRemoteStatusService(Reader, Owner).Handle(new GetRemoteStatusRequest(), Cancel)).Value;

        Assert.Equal((true, false, "another program holds 127.0.0.1:7494"), (status.Enabled, status.Listening, status.ClosedReason));
        Assert.Null((await _store.State(Cancel)).Value.ChangedAt);
    }

    [Fact]
    public async Task On_opens_the_port_records_it_and_answers_the_ssh_command()
    {
        var status = (await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel)).Value;

        Assert.Equal((true, true, 7494), (status.Enabled, status.Listening, status.RemotePort));
        Assert.Equal((true, "0123456789abcdef0123456789abcdef"), (status.Running, status.InstallId));
        Assert.Equal("ssh -N -L 7494:127.0.0.1:7494 owner@box", status.Tunnel);
        Assert.Equal("http://127.0.0.1:7494/app", status.Url);
        Assert.True((await _store.State(Cancel)).Value.Enabled);
    }

    [Fact]
    public async Task On_records_nothing_when_the_port_cannot_open()
    {
        _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);
        _listener.FailsToOpen = "the port is taken";

        var answer = await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel);

        Assert.Equal(SindriErrors.RemoteOff.Code, answer.Error.Code);
        Assert.False((await _store.State(Cancel)).Value.Enabled);
    }

    [Fact]
    public async Task Off_closes_the_port_ends_every_open_connection_and_keeps_the_devices()
    {
        _ = await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel);
        var paired = await Pair("phone");
        using var open = _connections.Register(paired.DeviceId);

        var status = (await new TurnRemoteOffService(Switch, Reader, Owner).Handle(new TurnRemoteOffRequest(), Cancel)).Value;

        Assert.Equal((false, false), (status.Enabled, status.Listening));
        Assert.True(open.Token.IsCancellationRequested);
        Assert.Equal("phone", Assert.Single(status.Devices).Name);
        Assert.Null(status.Devices[0].RevokedAt);
    }

    // why: an off that can't be recorded must still be off now; only the next start goes by the record
    [Fact]
    public async Task Off_closes_the_port_and_ends_every_connection_when_the_record_cannot_be_written()
    {
        _ = await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel);
        using var open = _connections.Register((await Pair("phone")).DeviceId);
        _store.FailsToWrite = SindriErrors.EngineUnavailable.With("the disk is full");

        var answer = await new TurnRemoteOffService(Switch, Reader, Owner).Handle(new TurnRemoteOffRequest(), Cancel);

        Assert.Equal(SindriErrors.EngineUnavailable.Code, answer.Error.Code);
        Assert.Contains("the disk is full", answer.Error.Message, StringComparison.Ordinal);
        Assert.Contains("the next start opens the port again", answer.Error.Message, StringComparison.Ordinal);
        Assert.False(_listener.Listening);
        Assert.True(open.Token.IsCancellationRequested);

        // it stays off, whatever the ledger says, and status says why, until an on is recorded
        Assert.True(_connections.Off);
        Assert.Equal(RemoteStatusReader.UnrecordedOff, (await Reader.Read(Cancel)).Value.ClosedReason);
        _ = await Switch.Start(Cancel);
        Assert.False(_listener.Listening);
        _ = await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel);
        Assert.True(_connections.Off);   // this on could not be recorded either
        _store.FailsToWrite = null;
        _ = await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel);
        Assert.Equal((false, true), (_connections.Off, _listener.Listening));
    }

    [Fact]
    public async Task A_code_is_minted_only_while_remote_access_is_on()
    {
        _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);
        var answer = await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel);

        Assert.Equal(SindriErrors.RemoteOff.Code, answer.Error.Code);
        Assert.Contains("fix: sindri remote on", answer.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_code_is_handed_out_while_the_port_is_opening_and_one_is_right_after()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Cancel);
        var service = new MintPairCodeService(_store, _entropy, _listener, Owner);

        var early = await service.Handle(new MintPairCodeRequest(), Cancel);
        _ = await _listener.Open(Cancel);
        var later = await service.Handle(new MintPairCodeRequest(), Cancel);

        Assert.Equal(SindriErrors.RemoteOff.Code, early.Error.Code);
        Assert.Contains("still opening", early.Error.Message, StringComparison.Ordinal);
        Assert.True(later.IsSuccess);
    }

    [Fact]
    public async Task The_minted_code_lives_five_minutes_and_pairs_a_named_device()
    {
        await Serving();

        var minted = (await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel)).Value;
        var paired = (await new PairDeviceService(_store, _entropy, Notice).Handle(new PairDeviceRequest(minted.Code.ToLowerInvariant(), "  my\u0007 phone  "), Cancel)).Value;

        Assert.Equal(KnownInstants.Epoch + TimeSpan.FromMinutes(5), minted.ExpiresAt);
        Assert.Equal("ssh -N -L 7494:127.0.0.1:7494 owner@box", minted.Tunnel);
        Assert.Equal("my phone", paired.Name);
        Assert.Equal(paired.DeviceId, (await _store.FindByToken(RemoteSecrets.Hash(paired.Token), Cancel)).Value?.Id);
    }

    [Fact]
    public async Task A_device_with_no_name_is_called_device_and_a_long_name_is_cut_to_64()
    {
        var unnamed = await Pair(name: null);
        var longNamed = await Pair(new string('n', 200));

        Assert.Equal("device", unnamed.Name);
        Assert.Equal(64, longNamed.Name.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("not a code at all, not a code!")]
    public async Task A_text_that_cannot_be_a_code_is_refused_and_changes_nothing(string? typed)
    {
        await Serving();
        var minted = (await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel)).Value;
        var service = new PairDeviceService(_store, _entropy, Notice);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(SindriErrors.RemotePairRefused.Code, (await service.Handle(new PairDeviceRequest(typed, "x"), Cancel)).Error.Code);
        }

        Assert.True((await service.Handle(new PairDeviceRequest(minted.Code, "phone"), Cancel)).IsSuccess);
    }

    [Fact]
    public async Task Wrong_codes_are_refused_and_the_right_code_still_pairs()
    {
        await Serving();
        var minted = (await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel)).Value;
        var service = new PairDeviceService(_store, _entropy, Notice);
        var wrong = RemoteSecrets.NewCode(_entropy);

        for (var attempt = 0; attempt < 12; attempt++)
        {
            Assert.Equal(SindriErrors.RemotePairRefused.Code, (await service.Handle(new PairDeviceRequest(wrong, "x"), Cancel)).Error.Code);
        }

        var right = await service.Handle(new PairDeviceRequest(minted.Code, "phone"), Cancel);

        Assert.True(right.IsSuccess);
        _ = Assert.Single((await _store.Devices(Cancel)).Value);
    }

    [Fact]
    public async Task Revoke_marks_the_device_and_ends_its_open_connections_and_no_other()
    {
        var phone = await Pair("phone");
        var laptop = await Pair("laptop");
        using var first = _connections.Register(phone.DeviceId);
        using var second = _connections.Register(phone.DeviceId);
        using var other = _connections.Register(laptop.DeviceId);

        var revoked = (await new RevokeDeviceService(_store, _connections, Owner).Handle(new RevokeDeviceRequest(phone.DeviceId), Cancel)).Value;

        Assert.Equal(2, revoked.Closed);
        _ = Assert.NotNull(revoked.Device.RevokedAt);
        Assert.True(first.Token.IsCancellationRequested && second.Token.IsCancellationRequested);
        Assert.False(other.Token.IsCancellationRequested);
        Assert.False((await _store.IsLive(phone.DeviceId, Cancel)).Value);
        Assert.True((await _store.IsLive(laptop.DeviceId, Cancel)).Value);
    }

    [Fact]
    public async Task A_connection_that_registered_before_it_rechecked_is_closed_whichever_side_of_the_revoke_it_fell_on()
    {
        var phone = await Pair("phone");
        var revoke = new RevokeDeviceService(_store, _connections, Owner);

        // the connection registered first: the revoke's cancel finds it
        using var before = _connections.Register(phone.DeviceId);
        _ = await revoke.Handle(new RevokeDeviceRequest(phone.DeviceId), Cancel);
        // the connection registered after the revoke committed: its re-check reads the revoke
        using var after = _connections.Register(phone.DeviceId);
        var live = (await _store.IsLive(phone.DeviceId, Cancel)).Value;

        Assert.True(before.Token.IsCancellationRequested);
        Assert.False(live);
    }

    [Fact]
    public async Task Revoking_twice_is_safe_and_an_unknown_device_is_not_found()
    {
        var phone = await Pair("phone");
        var revoke = new RevokeDeviceService(_store, _connections, Owner);

        var first = (await revoke.Handle(new RevokeDeviceRequest(phone.DeviceId), Cancel)).Value;
        _clock.Advance(TimeSpan.FromMinutes(1));
        var second = (await revoke.Handle(new RevokeDeviceRequest(phone.DeviceId), Cancel)).Value;
        var unknown = await revoke.Handle(new RevokeDeviceRequest(DeviceId.From("dev_" + new string('9', 32))), Cancel);

        Assert.Equal(first.Device.RevokedAt, second.Device.RevokedAt);
        Assert.Equal(SindriErrors.RemoteDeviceNotFound.Code, unknown.Error.Code);
    }

    [Fact]
    public async Task A_paired_device_is_refused_every_owner_step_and_nothing_changes()
    {
        var phone = await Pair("phone");
        using var open = _connections.Register(phone.DeviceId);
        var device = Device(phone.DeviceId);

        Assert.Equal(SindriErrors.AuthRefused.Code, (await new TurnRemoteOnService(Switch, Reader, device).Handle(new TurnRemoteOnRequest(), Cancel)).Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, (await new TurnRemoteOffService(Switch, Reader, device).Handle(new TurnRemoteOffRequest(), Cancel)).Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, (await new MintPairCodeService(_store, _entropy, _listener, device).Handle(new MintPairCodeRequest(), Cancel)).Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, (await new RevokeDeviceService(_store, _connections, device).Handle(new RevokeDeviceRequest(phone.DeviceId), Cancel)).Error.Code);

        Assert.True(_listener.Listening);
        Assert.True((await _store.State(Cancel)).Value.Enabled);
        Assert.False(open.Token.IsCancellationRequested);
        Assert.True((await _store.IsLive(phone.DeviceId, Cancel)).Value);
    }

    [Fact]
    public async Task A_paired_device_cant_turn_remote_access_back_on()
    {
        _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);

        var refused = await new TurnRemoteOnService(Switch, Reader, Device()).Handle(new TurnRemoteOnRequest(), Cancel);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.False((await _store.State(Cancel)).Value.Enabled);
        Assert.False(_listener.Listening);
    }

    [Fact]
    public async Task A_session_and_the_mate_may_turn_remote_access_on_and_mint_a_pair_code()
    {
        foreach (var caller in (FixedCallerContextAccessor[])[Session, Mate])
        {
            Assert.True((await new TurnRemoteOnService(Switch, Reader, caller).Handle(new TurnRemoteOnRequest(), Cancel)).IsSuccess);
            Assert.True((await new MintPairCodeService(_store, _entropy, _listener, caller).Handle(new MintPairCodeRequest(), Cancel)).IsSuccess);
        }

        Assert.True(_listener.Listening);
    }

    // why: the owner turns remote access off because something looks wrong; an agent in a sandbox must not open it again
    [Fact]
    public async Task A_sandboxed_session_cant_turn_remote_access_back_on()
    {
        _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);
        var sandboxed = new FixedCallerContextAccessor(A.Caller().Session().Build());

        var refused = await new TurnRemoteOnService(Switch, Reader, sandboxed).Handle(new TurnRemoteOnRequest(), Cancel);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.False((await _store.State(Cancel)).Value.Enabled);
        Assert.False(_listener.Listening);
        Assert.True((await new TurnRemoteOnService(Switch, Reader, Session).Handle(new TurnRemoteOnRequest(), Cancel)).IsSuccess);
    }

    [Fact]
    public async Task A_session_that_cant_be_told_from_a_sandboxed_one_gets_no_pair_code()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Cancel);
        var unproven = new FixedCallerContextAccessor(A.Caller().Session().Build());
        var unprovenMate = new FixedCallerContextAccessor(A.Caller().Build() with { IsMate = true });

        foreach (var caller in (FixedCallerContextAccessor[])[unproven, unprovenMate])
        {
            var answer = await new MintPairCodeService(_store, _entropy, _listener, caller).Handle(new MintPairCodeRequest(), Cancel);

            Assert.Equal(SindriErrors.AuthRefused.Code, answer.Error.Code);
            Assert.Contains("sandbox", answer.Error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_second_on_that_cant_be_recorded_leaves_the_open_port_open()
    {
        Assert.True((await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel)).IsSuccess);
        _store.FailsToWrite = SindriErrors.RemoteOff.With("the ledger is locked");

        var again = await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel);

        Assert.True(again.IsError);
        Assert.True(_listener.Listening);
    }

    [Fact]
    public async Task Off_finishes_when_a_cancel_callback_throws_and_on_works_afterwards()
    {
        var phone = await Pair("phone");
        using var open = _connections.Register(phone.DeviceId);
        await using var registration = open.Token.Register(static () => throw new InvalidOperationException("a callback"));

        Assert.True((await new TurnRemoteOffService(Switch, Reader, Owner).Handle(new TurnRemoteOffRequest(), Cancel)).IsSuccess);

        Assert.False(_listener.Listening);
        Assert.True((await new TurnRemoteOnService(Switch, Reader, Owner).Handle(new TurnRemoteOnRequest(), Cancel)).IsSuccess);
    }

    [Fact]
    public async Task No_pair_code_is_made_while_the_port_is_closed()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Cancel);
        _listener.FailsToOpen = "another program holds 127.0.0.1:7494";
        _ = await _listener.Open(Cancel);

        var answer = await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel);

        Assert.Equal(SindriErrors.RemoteOff.Code, answer.Error.Code);
        Assert.Contains("another program holds", answer.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pairing_leaves_a_line_and_a_banner_for_the_owner_without_the_code_or_the_credential()
    {
        using var home = new TempHome();
        var os = new FakeOsNotifier();
        using var file = new FileDeskNotices(new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml")), os, SliceHarness.Json);
        _ = await _store.SetEnabled(enabled: true, "human:cli", Cancel);
        _ = await _listener.Open(Cancel);
        var minted = (await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel)).Value;

        var paired = (await new PairDeviceService(_store, _entropy, new PairedNotice(_store, file)).Handle(new PairDeviceRequest(minted.Code, "phone"), Cancel)).Value;

        var line = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(home.Path, "notifications.jsonl"), Cancel));
        Assert.Contains("A device was paired with Sindri: 'phone'", line, StringComparison.Ordinal);
        Assert.Contains("sindri remote revoke " + paired.DeviceId.Value, line, StringComparison.Ordinal);
        Assert.Contains("let in by human:", line, StringComparison.Ordinal);
        Assert.DoesNotContain(minted.Code, line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(paired.Token, line, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal);
        Assert.Equal("needs-you", Assert.Single(os.Links));
    }

    [Fact]
    public async Task A_name_that_was_removed_before_is_said_in_the_notice()
    {
        var first = await Pair("phone");
        _ = await _store.Revoke(first.DeviceId, "human:cli", Cancel);

        _ = await Pair("phone");

        Assert.Equal([false, true], _notices.Sent.Select(static n => n.Text.Contains("removed before", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_notice_that_fails_leaves_the_device_paired()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Cancel);
        _ = await _listener.Open(Cancel);
        var minted = (await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel)).Value;

        var paired = await new PairDeviceService(_store, _entropy, new PairedNotice(_store, new BrokenNotices())).Handle(new PairDeviceRequest(minted.Code, "phone"), Cancel);

        Assert.True(paired.IsSuccess);
        Assert.True((await _store.IsLive(paired.Value.DeviceId, Cancel)).Value);
    }

    private sealed class BrokenNotices : IDeskNotices
    {
        public ValueTask<Result<bool>> Send(DeskNotice notice, CancellationToken cancellationToken) => throw new IOException("the disk is full");
    }

    [Fact]
    public async Task A_sandboxed_session_cant_read_remote_status()
    {
        var sandboxed = new FixedCallerContextAccessor(A.Caller().Session().Build());

        var refused = await new GetRemoteStatusService(Reader, sandboxed).Handle(new GetRemoteStatusRequest(), Cancel);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.True((await new GetRemoteStatusService(Reader, Session).Handle(new GetRemoteStatusRequest(), Cancel)).IsSuccess);
    }

    [Fact]
    public async Task A_session_may_revoke_a_device_and_turn_remote_access_off()
    {
        var phone = await Pair("phone");

        Assert.True((await new RevokeDeviceService(_store, _connections, Session).Handle(new RevokeDeviceRequest(phone.DeviceId), Cancel)).IsSuccess);
        Assert.True((await new TurnRemoteOffService(Switch, Reader, Session).Handle(new TurnRemoteOffRequest(), Cancel)).IsSuccess);

        Assert.False((await _store.IsLive(phone.DeviceId, Cancel)).Value);
    }

    [Fact]
    public async Task The_status_lists_devices_without_any_credential()
    {
        var phone = await Pair("phone");

        var owner = (await new GetRemoteStatusService(Reader, Owner).Handle(new GetRemoteStatusRequest(), Cancel)).Value;
        var device = await new GetRemoteStatusService(Reader, Device(phone.DeviceId)).Handle(new GetRemoteStatusRequest(), Cancel);

        Assert.Equal(phone.DeviceId, Assert.Single(owner.Devices).Id);
        Assert.Equal(SindriErrors.AuthRefused.Code, device.Error.Code);
    }

    [Fact]
    public async Task The_session_names_the_calling_device_until_it_is_revoked()
    {
        var phone = await Pair("phone");
        var service = new GetRemoteSessionService(_store, Device(phone.DeviceId));

        var live = (await service.Handle(new GetRemoteSessionRequest(), Cancel)).Value;
        _ = await _store.Revoke(phone.DeviceId, "human:cli", Cancel);
        var revoked = await service.Handle(new GetRemoteSessionRequest(), Cancel);
        var owner = await new GetRemoteSessionService(_store, Owner).Handle(new GetRemoteSessionRequest(), Cancel);

        Assert.Equal((phone.DeviceId, "phone"), (live.DeviceId, live.Name));
        Assert.Equal(SindriErrors.RemoteUnauthorized.Code, revoked.Error.Code);
        Assert.Equal(SindriErrors.RemoteUnauthorized.Code, owner.Error.Code);
    }

    private async Task Serving()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Cancel);
        _ = await _listener.Open(Cancel);
    }

    private async Task<PairDeviceResponse> Pair(string? name)
    {
        await Serving();
        var minted = (await new MintPairCodeService(_store, _entropy, _listener, Owner).Handle(new MintPairCodeRequest(), Cancel)).Value;
        return (await new PairDeviceService(_store, _entropy, Notice).Handle(new PairDeviceRequest(minted.Code, name), Cancel)).Value;
    }
}
