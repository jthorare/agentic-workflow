using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

// A call says how it ended before the link is free again, and the person can tap in between (#6987). Here the tap is made from inside that report.
public sealed class TapAtTheEndTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_tapped_as_the_failure_is_told_makes_a_new_try()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.Reachable = false;
        var tap = Tap(f, LinkPhase.Failed, () =>
        {
            f.Machine.Reachable = true;
            return f.Link.Connect(LinkFixture.Ct).AsTask();
        });

        _ = await f.Connect();
        var second = LinkFixture.Unwrap(await await tap);

        Assert.Equal(LinkPhase.Connected, second.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_yes_to_the_host_key_tapped_as_the_question_is_told_connects()
    {
        var f = new LinkFixture();
        f.Rig.AuthorizeKey();
        var tap = Tap(f, LinkPhase.CheckingHostKey, () => f.Link.TrustHostKey(LinkFixture.Ct).AsTask());

        _ = await f.Connect();
        var second = LinkFixture.Unwrap(await await tap);

        Assert.Equal(LinkPhase.Connected, second.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_tapped_as_a_disconnect_tells_idle_connects()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var tap = Tap(f, LinkPhase.Idle, () => f.Link.Connect(LinkFixture.Ct).AsTask());

        _ = await f.Link.Disconnect();
        var second = LinkFixture.Unwrap(await await tap);

        Assert.Equal(LinkPhase.Connected, second.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_disconnect_after_such_a_tap_wins_and_opens_nothing_more()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.Reachable = false;
        Task<Result<LinkState>>? closing = null;
        var tap = Tap(f, LinkPhase.Failed, () =>
        {
            f.Machine.Reachable = true;
            var connect = f.Link.Connect(LinkFixture.Ct).AsTask();
            closing = f.Link.Disconnect().AsTask();
            return connect;
        });

        _ = await f.Connect();
        _ = await await tap;
        _ = await closing!;

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
        Assert.Equal(f.Transport.ForwardsOpened, f.Transport.ForwardsDisposed);
    }

    // the tap made when the first state of this phase is told, once
    private static Task<Task<Result<LinkState>>> Tap(LinkFixture f, LinkPhase at, Func<Task<Result<LinkState>>> tap)
    {
        var made = new TaskCompletionSource<Task<Result<LinkState>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Rig.Observer.OnChanged = state =>
        {
            if (state.Phase == at)
            {
                f.Rig.Observer.OnChanged = null;
                made.SetResult(tap());
            }
        };

        return made.Task;
    }
}
