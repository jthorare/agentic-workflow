using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>The phone app's link, which has no limit of tries: it ends only for what a person has to change.</summary>
public sealed class KeepTryingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task The_pauses_grow_to_30_seconds_each_shortened_by_a_fifth_at_most()
    {
        var f = await Lost(static m => m.Reachable = false);

        await f.Until(() => f.Link.State.Attempt == 8);

        var waits = f.Rig.Observer.States.Select((s, i) => (s, At: f.Rig.Observer.Times[i]))
            .Where(static x => x.s.NextTry is not null)
            .Select(static x => (x.s.NextTry!.Value - x.At).TotalSeconds)
            .Take(7)
            .ToList();
        double[] most = [1, 2, 4, 8, 16, 30, 30];
        Assert.Equal(most.Length, waits.Count);
        Assert.All(waits.Zip(most), static x => Assert.InRange(x.First, x.Second * 0.8, x.Second));
        // why: seven waits that all drew no shortening at all are a chance of one in 10^16
        Assert.NotEqual(most, waits);
        _ = await f.Link.Disconnect();
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LinkFailure.Unreachable)]
    [InlineData(LinkFailure.SindriNotRunning)]
    [InlineData(LinkFailure.ForwardingRefused)]
    public async Task No_number_of_tries_ends_the_link(LinkFailure met)
    {
        var f = await Lost(m => Arrange(m, met));

        await f.Until(() => f.Link.State.Attempt == LinkRules.ReconnectTries + 1);

        Assert.Equal((LinkPhase.Reconnecting, met), (f.Link.State.Phase, f.Link.State.LastTry));
        _ = await f.Link.Disconnect();
    }

    // why: a wrong user is a refused key to the phone, and an unknown host key is one that is not the pinned one
    [Theory, Trait("Lane", "unit")]
    [InlineData(LinkFailure.KeyRejected)]
    [InlineData(LinkFailure.HostKeyChanged)]
    [InlineData(LinkFailure.RemoteOff)]
    [InlineData(LinkFailure.SindriNotInstalled)]
    public async Task What_a_person_has_to_change_ends_the_link_at_the_first_try(LinkFailure met)
    {
        var f = await Lost(m => Arrange(m, met));

        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);
        var opens = f.Transport.Opens;
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        await Task.Delay(50, LinkFixture.Ct);

        Assert.Equal((met, opens), (f.Link.State.Failure, f.Transport.Opens));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_phones_own_refused_key_still_ends_the_link()
    {
        var f = await Lost(static _ => { });
        f.Rig.Secrets.Refuses = true;

        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal((LinkFailure.ConnectionLost, true), (f.Link.State.Failure, f.Link.State.KeyUnusable));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Retry_and_a_changed_network_end_a_long_pause(bool changedNetwork)
    {
        var f = await Lost(static m => m.Reachable = false);
        await f.Until(() => f.Link.State.Attempt == 6);
        await f.Clock.Armed();
        await f.Clock.Step(LinkRules.DialGap);
        var (opens, at) = (f.Transport.Opens, f.Clock.GetUtcNow());
        Assert.True(f.Link.State.NextTry > at);

        if (changedNetwork)
        {
            _ = f.Link.NetworkChanged();
        }
        else
        {
            _ = f.Link.DialNow();
        }

        await LinkFixture.Eventually(() => f.Transport.Opens == opens + 1);
        Assert.Equal(at, f.Clock.GetUtcNow());
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_dials_while_the_app_is_away_and_the_return_dials()
    {
        var f = await Lost(static m => m.Reachable = false);
        await f.Until(() => f.Link.State.Attempt == 6);
        await f.Clock.Armed();
        _ = f.Link.Suspend();
        var opens = f.Transport.Opens;

        f.Clock.Advance(TimeSpan.FromHours(1));
        await Task.Delay(50, LinkFixture.Ct);
        Assert.Equal(opens, f.Transport.Opens);
        f.Machine.Reachable = true;
        _ = f.Link.Resume();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(opens + 1, f.Transport.Opens);
        _ = await f.Link.Disconnect();
    }

    // A link that was up, then dropped with the computer as `away` leaves it.
    private static async Task<LinkFixture> Lost(Action<FakeComputer> away)
    {
        var f = new LinkFixture(keepTrying: true);
        _ = await f.Connected();
        away(f.Machine);
        f.Transport.Drop();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        return f;
    }

    private static void Arrange(FakeComputer machine, LinkFailure met)
    {
        switch (met)
        {
            case LinkFailure.Unreachable:
                machine.Reachable = false;
                break;
            case LinkFailure.SindriNotRunning:
                machine.SindriRunning = false;
                break;
            case LinkFailure.ForwardingRefused:
                machine.RefuseForward = true;
                break;
            case LinkFailure.KeyRejected:
                machine.AuthorizedKeys = string.Empty;
                break;
            case LinkFailure.HostKeyChanged:
                machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);
                break;
            case LinkFailure.RemoteOff:
                machine.RemoteEnabled = false;
                break;
            default:
                machine.SindriInstalled = false;
                break;
        }
    }
}
