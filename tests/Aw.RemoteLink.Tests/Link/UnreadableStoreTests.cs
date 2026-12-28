using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

[Trait("Lane", "unit")]
public sealed class UnreadableStoreTests
{
    private static async Task<LinkFixture> Damaged()
    {
        var f = new LinkFixture();
        await f.Known();
        await f.Rig.Secrets.Save(f.Rig.Typed.Id, StoredLink.Unreadable, LinkFixture.Ct);
        return f;
    }

    [Fact]
    public async Task A_connect_dials_nothing_and_asks_about_no_fingerprint()
    {
        var f = await Damaged();

        var state = await f.Connect();

        Assert.Equal(LinkFailure.SavedIdentityUnreadable, state.Failure);
        Assert.Null(state.HostKey);
        Assert.DoesNotContain(LinkPhase.Reaching, f.Phases);
        Assert.Equal(StoredLink.Unreadable, await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct));
    }

    [Fact]
    public async Task No_password_goes_to_a_computer_whose_fingerprint_cannot_be_compared()
    {
        var f = await Damaged();

        var state = LinkFixture.Unwrap(await f.Link.InstallKey(new LinkPassword("made-up"), LinkFixture.Ct));

        Assert.Equal(LinkFailure.SavedIdentityUnreadable, state.Failure);
        Assert.DoesNotContain(LinkPhase.Reaching, f.Phases);
    }

    [Fact]
    public async Task Starting_sindri_and_removing_the_key_refuse_as_well()
    {
        var f = await Damaged();

        var started = LinkFixture.Unwrap(await f.Link.StartSindri(LinkFixture.Ct));
        var removed = LinkFixture.Unwrap(await f.Link.RemoveKeyFromComputer(LinkFixture.Ct));

        Assert.Equal((LinkFailure.SavedIdentityUnreadable, LinkFailure.SavedIdentityUnreadable), (started.Failure, removed.Failure));
        Assert.DoesNotContain(LinkPhase.Reaching, f.Phases);
    }

    [Fact]
    public async Task Checking_the_fingerprint_again_is_a_tap_that_asks_before_it_pairs()
    {
        var f = await Damaged();
        _ = await f.Connect();

        var asked = LinkFixture.Unwrap(await f.Link.CheckFingerprintAgain(LinkFixture.Ct));

        Assert.Equal(LinkPhase.CheckingHostKey, asked.Phase);
        Assert.False(asked.HostKey!.IsChanged);
        var connected = LinkFixture.Unwrap(await f.Link.TrustHostKey(LinkFixture.Ct));
        Assert.Equal(LinkPhase.Connected, connected.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact]
    public async Task There_is_nothing_to_check_again_on_a_computer_that_reads_fine()
    {
        var f = new LinkFixture();
        await f.Known();

        var result = await f.Link.CheckFingerprintAgain(LinkFixture.Ct);

        Assert.True(result.IsError);
    }
}
