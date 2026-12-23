using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class HardeningTests
{
    private const string Hostile = "'; rm -rf ~ #";

    [Fact, Trait("Lane", "unit")]
    public async Task A_cancellation_nobody_asked_for_is_a_failure_and_not_the_persons_own_cancel()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Http.ThrowsOnTimeout = true;

        var state = await f.Connect();

        Assert.Equal((LinkPhase.Failed, LinkFailure.Other), (state.Phase, state.Failure));
        Assert.NotEmpty(state.Detail ?? string.Empty);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_disconnect_while_the_new_credential_is_written_keeps_it_so_the_phone_pairs_once()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Gate.PauseAt(FakeStep.Save);
        var connect = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Rig.Gate.Reached(FakeStep.Save);

        var disconnect = f.Link.Disconnect().AsTask();
        f.Rig.Gate.Release(FakeStep.Save);
        _ = await connect;
        _ = await disconnect;
        var again = await f.Connect();

        Assert.Equal(LinkPhase.Connected, again.Phase);
        Assert.Equal(1, f.Machine.PairsMinted);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_device_name_with_shell_text_is_in_no_command_and_only_in_the_http_pair_call()
    {
        var f = new LinkFixture(deviceName: Hostile);
        await f.Rig.PinHostKey();

        _ = await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct);

        Assert.DoesNotContain(f.Transport.Commands, static c => c.Contains("rm -rf", StringComparison.Ordinal));
        Assert.Contains(f.Http.Calls, static c => c.Contains(Hostile, StringComparison.Ordinal));
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_display_name_with_shell_text_is_in_no_command()
    {
        var f = new LinkFixture();
        var computer = A.Computer().WithName(Hostile).Build();
        var link = f.Rig.Links.For(computer).Value;
        await f.Rig.PinHostKey();
        f.Rig.AuthorizeKey();

        _ = await link.Connect(LinkFixture.Ct);

        Assert.DoesNotContain(f.Transport.Commands, static c => c.Contains("rm -rf", StringComparison.Ordinal));
        _ = await link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Adding_the_key_before_the_host_key_is_pinned_asks_first_and_sends_no_password()
    {
        var f = new LinkFixture();

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Equal(LinkPhase.CheckingHostKey, state.Phase);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.Empty(f.Transport.SignIns);
        Assert.Empty(f.Transport.Commands);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_the_host_key_is_trusted_adding_the_key_goes_through_and_sends_the_password_once()
    {
        var f = new LinkFixture();
        _ = await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct);
        Assert.Equal(LinkPhase.Idle, LinkFixture.Unwrap(await f.Link.TrustHostKey(LinkFixture.Ct)).Phase);
        Assert.Equal(0, f.Transport.PasswordUses);

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.Equal(1, f.Transport.PasswordUses);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Adding_the_key_when_the_host_key_changed_stops_and_never_sends_the_password()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();
        f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256somebodyelse", 256);

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Equal(LinkFailure.HostKeyChanged, state.Failure);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.Empty(f.Transport.SignIns);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lost_link_ends_as_ConnectionLost_after_the_bounded_tries_with_the_last_cause()
    {
        var f = new LinkFixture(reconnectTries: 6);
        _ = await f.Connected();
        f.Machine.Reachable = false;

        f.Transport.Drop();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.ConnectionLost, f.Link.State.Failure);
        Assert.False(string.IsNullOrWhiteSpace(f.Link.State.Detail));
        Assert.Equal(7, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resume_after_the_link_was_lost_starts_a_connect_again()
    {
        var f = new LinkFixture(reconnectTries: 3);
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Failure == LinkFailure.ConnectionLost);
        f.Machine.Reachable = true;

        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_connect_that_never_reaches_the_computer_is_Unreachable_not_ConnectionLost()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.Reachable = false;

        Assert.Equal(LinkFailure.Unreachable, (await f.Connect()).Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Trusting_another_computer_forgets_the_paired_install_and_the_credential_in_one_write_then_pairs_anew()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Machine.Install = FakeComputer.OtherInstall;
        var changed = await f.Connect();
        Assert.Equal(LinkFailure.ComputerChanged, changed.Failure);
        var writesBefore = f.Rig.Secrets.Writes.Count;

        var state = LinkFixture.Unwrap(await f.Link.TrustComputerChange(LinkFixture.Ct));

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.EndsWith("credential= paired=", f.Rig.Secrets.Writes.ElementAt(writesBefore), StringComparison.Ordinal);
        var stored = await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct);
        Assert.Equal("credential-2", stored.Credential!.Value);
        Assert.Equal(FakeComputer.OtherInstall, stored.Paired!.Install);
        Assert.Equal(1, f.Http.CredentialsSeen.Count(static c => c == "credential-1"));
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Trusting_a_computer_change_when_none_waits_is_refused()
    {
        var f = new LinkFixture();
        _ = await f.Connected();

        var result = await f.Link.TrustComputerChange(LinkFixture.Ct);

        Assert.True(result.IsError);
        Assert.Equal(RemoteLinkErrors.NotNow.Code, result.Error.Code);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remote_access_on_but_not_listening_ends_with_the_cleaned_closed_reason()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.Listening = false;
        f.Machine.ClosedReason = "port 7411 is in use";

        var state = await f.Connect();

        Assert.Equal(LinkPhase.Failed, state.Phase);
        Assert.NotEqual(LinkFailure.RemoteOff, state.Failure);
        Assert.Contains("port 7411 is in use", state.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remote_access_turned_off_by_a_person_is_RemoteOff()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.RemoteEnabled = false;

        Assert.Equal(LinkFailure.RemoteOff, (await f.Connect()).Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Every_dial_takes_the_remote_port_from_the_status()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Machine.RemotePort = 7433;

        _ = await f.Connect();

        Assert.Equal([7411, 7433], f.Transport.ForwardedPorts);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reconnect_takes_the_remote_port_from_the_status_too()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.RemotePort = 7455;

        f.Transport.Drop();
        await f.Until(() => f.Transport.ForwardedPorts.Count == 2 && f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal([7411, 7455], f.Transport.ForwardedPorts);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dial_that_throws_in_the_reconnect_loop_ends_in_a_failed_state_the_observer_sees()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Transport.ThrowOnOpen = new InvalidOperationException("boom from open");

        f.Transport.Drop();
        await f.Until(() => f.Link.State.Detail?.Contains("boom from open", StringComparison.Ordinal) == true);

        Assert.Equal(LinkPhase.Failed, f.Link.State.Phase);
        Assert.Contains(f.Rig.Observer.States, static s => s.Detail?.Contains("boom from open", StringComparison.Ordinal) == true);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dial_that_throws_in_the_connect_after_resume_ends_in_a_failed_state_the_observer_sees()
    {
        var f = new LinkFixture(reconnectTries: 3);
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Failure == LinkFailure.ConnectionLost);
        f.Transport.ThrowOnOpen = new InvalidOperationException("boom from open");

        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Detail?.Contains("boom from open", StringComparison.Ordinal) == true);

        Assert.Equal(LinkPhase.Failed, f.Link.State.Phase);
        Assert.Contains(f.Rig.Observer.States, static s => s.Detail?.Contains("boom from open", StringComparison.Ordinal) == true);
    }
}
