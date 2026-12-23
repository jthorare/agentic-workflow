using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class PairingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task The_first_connect_pairs_once_stores_the_credential_and_the_install_it_belongs_to()
    {
        var f = new LinkFixture();

        _ = await f.Connected();

        var stored = await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct);
        Assert.Equal(1, f.Machine.PairsMinted);
        Assert.Equal("credential-1", stored.Credential!.Value);
        Assert.Equal(FakeComputer.FirstInstall, stored.Paired!.Install);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_pair_code_goes_over_the_forward_only_and_is_in_no_command_state_or_stored_value()
    {
        var f = new LinkFixture();
        f.Machine.PairCode = "ZZZZZ-QQQQQ-77777";

        _ = await f.Connected();

        Assert.Equal(["ZZZZZ-QQQQQ-77777"], f.Http.CodesSeen);
        Assert.DoesNotContain("ZZZZZ", f.Everything(), StringComparison.Ordinal);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_connect_uses_the_stored_credential_and_mints_no_new_code()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();

        _ = await f.Connect();

        Assert.Equal(1, f.Machine.PairsMinted);
        Assert.Contains("credential-1", f.Http.CredentialsSeen, StringComparer.Ordinal);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Sindri_failing_to_read_its_data_keeps_the_pairing_and_says_so()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Http.CheckSaysDataUnreadable = true;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.SindriDataUnreadable, state.Failure);
        var stored = await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct);
        Assert.Equal("credential-1", stored.Credential!.Value);
        Assert.Equal(1, f.Machine.PairsMinted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_credential_the_computer_forgot_ends_a_connect_with_AccessEnded_and_keeps_the_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Http.RevokeAll();

        var state = await f.Connect();

        Assert.Equal(LinkFailure.AccessEnded, state.Failure);
        Assert.Equal(1, f.Machine.PairsMinted);
        Assert.NotNull((await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct)).Credential);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pairing_again_mints_a_new_code_and_replaces_the_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Http.RevokeAll();
        _ = await f.Connect();

        var state = LinkFixture.Unwrap(await f.Link.PairAgain(LinkFixture.Ct));

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.Equal(2, f.Machine.PairsMinted);
        Assert.Equal("credential-2", (await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct)).Credential!.Value);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_answering_forbidden_or_unavailable_is_not_AccessEnded_and_keeps_the_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Http.CheckSaysOther = true;

        var state = await f.Connect();

        Assert.Equal(LinkPhase.Failed, state.Phase);
        Assert.NotEqual(LinkFailure.AccessEnded, state.Failure);
        Assert.NotNull((await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct)).Credential);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_different_install_id_than_the_paired_one_ends_with_ComputerChanged_before_any_secret_is_sent()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        var checksBefore = f.Http.CredentialsSeen.Count;
        f.Machine.Install = FakeComputer.OtherInstall;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.ComputerChanged, state.Failure);
        Assert.NotNull(state.InstallChange);
        Assert.Equal(checksBefore, f.Http.CredentialsSeen.Count);
        Assert.Equal(1, f.Machine.PairsMinted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_forward_that_answers_with_another_install_id_than_the_status_ends_with_ComputerChanged_before_any_secret()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.Served = FakeComputer.OtherInstall;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.ComputerChanged, state.Failure);
        Assert.NotNull(state.InstallChange);
        Assert.Empty(f.Http.CodesSeen);
        Assert.Empty(f.Http.CredentialsSeen);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_pair_code_ends_with_Other_and_stores_no_credential()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Http.RefusePair = true;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.Other, state.Failure);
        Assert.Null((await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct)).Credential);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pair_again_while_connected_is_refused_as_not_now()
    {
        var f = new LinkFixture();
        _ = await f.Connected();

        var result = await f.Link.PairAgain(LinkFixture.Ct);

        Assert.True(result.IsError);
        Assert.Equal(RemoteLinkErrors.NotNow.Code, result.Error.Code);
        _ = await f.Link.Disconnect();
    }
}
