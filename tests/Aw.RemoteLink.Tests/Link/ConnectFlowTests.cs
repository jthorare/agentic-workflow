using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class ConnectFlowTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Connect_reaches_connected_with_the_forwarded_port()
    {
        var f = new LinkFixture();
        await f.Known();

        var state = await f.Connect();

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.True(state.LocalPort > 50000);
        Assert.Equal(1, f.Transport.ForwardsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Connect_walks_reaching_signing_in_checking_sindri_opening_port_and_pairing_in_order()
    {
        var f = new LinkFixture();
        await f.Known();

        _ = await f.Connect();

        Assert.Equal(
            [LinkPhase.Reaching, LinkPhase.SigningIn, LinkPhase.CheckingSindri, LinkPhase.OpeningPort, LinkPhase.Pairing, LinkPhase.Connected],
            f.Phases.Distinct().ToList());
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_connect_asks_about_the_host_key_and_sends_no_password_and_no_command()
    {
        var f = new LinkFixture();

        var state = await f.Connect();

        Assert.Equal(LinkPhase.CheckingHostKey, state.Phase);
        Assert.Equal(f.Machine.HostKey.Sha256, state.HostKey!.Sha256);
        Assert.False(state.HostKey.IsChanged);
        Assert.Empty(f.Transport.Commands);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.Equal(0, f.Transport.SessionsOpened);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Trusting_the_host_key_pins_it_and_goes_on_to_the_key_sign_in()
    {
        var f = new LinkFixture();
        f.Rig.AuthorizeKey();
        _ = await f.Connect();

        var state = LinkFixture.Unwrap(await f.Link.TrustHostKey(LinkFixture.Ct));

        Assert.Equal(LinkPhase.Connected, state.Phase);
        var stored = await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct);
        Assert.Equal(f.Machine.HostKey.Sha256, stored.Pin!.Sha256);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_connect_with_the_pinned_key_asks_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();

        var state = await f.Connect();

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.DoesNotContain(LinkPhase.CheckingHostKey, f.Phases);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_host_key_asks_again_naming_the_old_key_and_never_signs_in_before_the_answer()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256differentfingerprint", 256);

        var state = await f.Connect();

        Assert.Equal(LinkPhase.CheckingHostKey, state.Phase);
        Assert.True(state.HostKey!.IsChanged);
        Assert.NotNull(state.HostKey.OldSha256);
        Assert.Equal(0, f.Transport.SessionsOpened);
        Assert.Empty(f.Transport.SignIns);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Trusting_a_changed_host_key_replaces_the_pin_and_forgets_the_old_pairing()
    {
        var f = new LinkFixture();
        f.Rig.AuthorizeKey();
        await f.Rig.Secrets.Save(
            f.Rig.Typed.Id,
            new StoredLink(new HostKeyPin("ssh-ed25519", "old"), new DeviceCredential("old-credential"), new PairedInstall(FakeComputer.FirstInstall, new DeviceId("d"))),
            LinkFixture.Ct);
        var asked = await f.Connect();
        Assert.True(asked.HostKey!.IsChanged);

        _ = await f.Link.TrustHostKey(LinkFixture.Ct);

        var stored = await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct);
        Assert.Equal(f.Machine.HostKey.Sha256, stored.Pin!.Sha256);
        Assert.DoesNotContain("old-credential", f.Http.CredentialsSeen, StringComparer.Ordinal);
        var firstWriteOfNewPin = f.Rig.Secrets.Writes.First(w => w.Contains(f.Machine.HostKey.Sha256, StringComparison.Ordinal));
        Assert.EndsWith("credential= paired=", firstWriteOfNewPin, StringComparison.Ordinal);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Trusting_with_no_question_waiting_is_refused()
    {
        var f = new LinkFixture();

        var result = await f.Link.TrustHostKey(LinkFixture.Ct);

        Assert.True(result.IsError);
        Assert.Equal(RemoteLinkErrors.NotNow.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unknown_key_ends_with_KeyRejected_so_the_app_can_offer_to_add_the_key()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();

        var state = await f.Connect();

        Assert.Equal(LinkPhase.Failed, state.Phase);
        Assert.Equal(LinkFailure.KeyRejected, state.Failure);
        Assert.Equal(0, f.Transport.PasswordUses);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Adding_the_key_with_the_computers_login_writes_the_phones_line_and_connects_by_key()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.Contains(f.Rig.KeyLine, f.Machine.AuthorizedKeys, StringComparison.Ordinal);
        Assert.Equal(["password", "key:ssh-ed25519"], f.Transport.SignIns.Take(2).ToList());
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_login_secret_appears_in_no_command_state_stored_value_or_http_call()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();
        var secret = "unmistakable-8841";
        f.Machine.Password = secret;

        _ = await f.Link.InstallKey(new LinkPassword(secret), LinkFixture.Ct);

        Assert.DoesNotContain("unmistakable", f.Everything(), StringComparison.Ordinal);
        _ = await f.Link.Disconnect();
    }

    // why: the phone notes on its disk that the key goes out as this step is told, and a full disk throws from there
    [Fact, Trait("Lane", "unit")]
    public async Task A_key_step_that_the_phone_can_t_note_adds_no_key_and_closes_its_session()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();
        f.Rig.Observer.OnChanged = static state =>
        {
            if (state.Phase == LinkPhase.InstallingKey)
            {
                throw new IOException("the disk is full");
            }
        };

        _ = await Assert.ThrowsAsync<IOException>(async () => await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Null(f.Machine.AuthorizedKeys);
        Assert.True(Assert.Single(f.Transport.Sessions).Disposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_wrong_password_ends_with_WrongPassword_and_it_is_not_kept()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword("not-it-1234"), LinkFixture.Ct));

        Assert.Equal(LinkFailure.WrongPassword, state.Failure);
        Assert.Null(f.Machine.AuthorizedKeys);
        Assert.DoesNotContain("not-it-1234", f.Everything(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_computer_that_takes_no_passwords_ends_with_PasswordsNotAllowed()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();
        f.Machine.PasswordsAllowed = false;

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Equal(LinkFailure.PasswordsNotAllowed, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_key_refused_right_after_it_was_added_ends_with_KeyRejectedAfterInstall()
    {
        var f = new LinkFixture();
        await f.Rig.PinHostKey();
        f.Transport.PassNextOpen();
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.KeyRejected, "permission denied (publickey)"));

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword(f.Machine.Password), LinkFixture.Ct));

        Assert.Equal(LinkFailure.KeyRejectedAfterInstall, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Removing_the_key_deletes_only_the_phones_line_and_ends_idle()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.AuthorizedKeys = "ssh-ed25519 AAAAother person@host\n" + f.Machine.AuthorizedKeys;

        var state = LinkFixture.Unwrap(await f.Link.RemoveKeyFromComputer(LinkFixture.Ct));

        Assert.Equal(LinkPhase.Idle, state.Phase);
        Assert.Equal("ssh-ed25519 AAAAother person@host\n", f.Machine.AuthorizedKeys);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_without_pairing_uses_the_stored_credential_and_never_pairs()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        _ = Assert.Single(f.Http.CodesSeen);

        Assert.Equal(LinkPhase.Connected, LinkFixture.Unwrap(await f.Link.ConnectWithoutPairing(LinkFixture.Ct)).Phase);
        _ = await f.Link.Disconnect();
        f.Http.RevokeAll();
        Assert.Equal(LinkFailure.AccessEnded, LinkFixture.Unwrap(await f.Link.ConnectWithoutPairing(LinkFixture.Ct)).Failure);
        _ = Assert.Single(f.Http.CodesSeen);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_without_pairing_to_a_new_computer_asks_nothing_and_pairs_nothing()
    {
        var f = new LinkFixture();

        var state = LinkFixture.Unwrap(await f.Link.ConnectWithoutPairing(LinkFixture.Ct));

        Assert.Equal((LinkPhase.Failed, LinkFailure.HostKeyChanged), (state.Phase, state.Failure));
        Assert.Empty(f.Http.CodesSeen);
    }

    // The phone signed in with the key, so a file without the phone's line means that the computer takes the key from somewhere else.
    [Fact, Trait("Lane", "unit")]
    public async Task Removing_a_key_whose_line_is_not_there_is_a_failure_because_the_key_just_worked()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.AuthorizedKeys = f.Rig.KeyLine.Split(" sindri-phone")[0] + " pasted by hand\n";

        var state = LinkFixture.Unwrap(await f.Link.RemoveKeyFromComputer(LinkFixture.Ct));

        Assert.Equal((LinkPhase.Failed, LinkFailure.Other), (state.Phase, state.Failure));
        Assert.Contains("still takes this phone's key", state.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connection_refused_by_the_computer_is_ConnectionRefused()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Refused, "connection refused"));

        var state = await f.Connect();

        Assert.Equal(LinkFailure.ConnectionRefused, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_computer_the_network_does_not_reach_is_Unreachable()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.Reachable = false;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.Unreachable, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Text_from_the_computer_is_cleaned_before_it_reaches_the_state()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Refused, "boom\u001b[31m red\u0007\n\n" + new string('x', 400)));

        var state = await f.Connect();

        Assert.DoesNotContain('\u001b', state.Detail!);
        Assert.DoesNotContain('\u0007', state.Detail ?? string.Empty);
        Assert.True(state.Detail!.Length <= LinkRules.CleanLimit + 1);
    }
}
