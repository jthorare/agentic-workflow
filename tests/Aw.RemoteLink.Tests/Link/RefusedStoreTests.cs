using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A phone's keychain can refuse a call. That ends the call as a failure with the reason, and never as an exception that nobody catches.</summary>
[Trait("Lane", "unit")]
public sealed class RefusedStoreTests
{
    [Fact]
    public async Task A_connect_ends_failed_with_the_reason_and_the_next_one_works()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Secrets.Refuses = true;

        var state = await f.Connect();
        Assert.Equal((LinkPhase.Failed, LinkFailure.Other), (state.Phase, state.Failure));
        Assert.Contains("keychain", state.Detail, StringComparison.Ordinal);

        f.Rig.Secrets.Refuses = false;
        Assert.Equal(LinkPhase.Connected, (await f.Connect()).Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact]
    public async Task Taking_the_key_off_says_it_too()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Keys.Refuses = true;

        var state = LinkFixture.Unwrap(await f.Link.RemoveKeyFromComputer(LinkFixture.Ct));

        Assert.Equal((LinkPhase.Failed, LinkFailure.Other), (state.Phase, state.Failure));
        Assert.Contains("its key", state.Detail, StringComparison.Ordinal);
    }
}
