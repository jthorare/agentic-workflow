using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.RemoteLink.Tests.Support;

/// <summary>One computer link over fakes and a clock the test steps.</summary>
internal sealed class LinkFixture
{
    internal LinkFixture(string deviceName = "joi-phone", int reconnectTries = LinkRules.ReconnectTries)
    {
        Clock = new SteppedClock(new FakeTimeProvider(KnownInstants.Epoch));
        Rig = new LinkRig(Clock, deviceName, reconnectTries);
    }

    internal static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal SteppedClock Clock { get; }

    internal LinkRig Rig { get; }

    internal ComputerLink Link => Rig.Link;

    internal FakeComputer Machine => Rig.Machine;

    internal FakeSshTransport Transport => Rig.Transport;

    internal FakeLinkHttp Http => Rig.Http;

    internal IReadOnlyList<LinkPhase> Phases => Rig.Observer.Phases;

    /// <summary>The key is on the computer and the host key is pinned: the person has been through the first connect before.</summary>
    internal async Task Known()
    {
        Rig.AuthorizeKey();
        await Rig.PinHostKey();
    }

    internal async Task<LinkState> Connect() => Unwrap(await Link.Connect(Ct));

    /// <summary>A computer the phone knows, connected and paired.</summary>
    internal async Task<LinkState> Connected()
    {
        await Known();
        var state = await Connect();
        Assert.Equal(LinkPhase.Connected, state.Phase);
        return state;
    }

    internal static LinkState Unwrap(Result<LinkState> result)
    {
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    /// <summary>Steps the clock a second at a time until <paramref name="done"/> holds.</summary>
    internal async Task Until(Func<bool> done)
    {
        for (var steps = 0; !done(); steps++)
        {
            Assert.True(steps < 600, $"the link didn't get there in 600 steps: {Link.State}, {string.Join(' ', Phases)}");
            await Clock.Armed(done);
            if (!done())
            {
                await Clock.Step(TimeSpan.FromSeconds(1), done);
            }
        }
    }

    /// <summary>
    /// Waits for <paramref name="done"/> and leaves the clock alone. For an answer that is on its way after a return: a step there would pass
    /// <see cref="LinkRules.ReturnPatience"/> and start a second dial.
    /// </summary>
    internal static async Task Eventually(Func<bool> done)
    {
        for (var waited = 0; !done(); waited += 2)
        {
            Assert.True(waited < 5000, "the link didn't get there within 5 s");
            await Task.Delay(2, Ct);
        }
    }

    /// <summary>
    /// Waits until the link's keeper has taken a "check now", twice: it takes the second one only after it has done everything that was due before the
    /// first. It asks for a check, so use it where one changes nothing: with the app off the screen, in a race or while the link is made again.
    /// </summary>
    internal async Task Turned()
    {
        for (var turn = 0; turn < 2; turn++)
        {
            Link.CheckNow();
            var began = TimeProvider.System.GetTimestamp();
            while (Link.IsCheckAsked)
            {
                Assert.True(TimeProvider.System.GetElapsedTime(began) < TimeSpan.FromSeconds(5), "the link didn't take a check within 5 s");
                await Task.Yield();
            }
        }
    }

    /// <summary>Waits until no dial that no person asked for is left and the keeper has ended: from here nothing dials by itself.</summary>
    internal async Task AtRest()
    {
        await Until(() => !Link.IsDialPending);
        await Link.KeeperRun.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Ct);
    }

    /// <summary>Waits for the keeper's next try that reads the key, and for that try to end. Call it before what makes the try, and await it after.</summary>
    internal async Task NextTry()
    {
        var read = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        Rig.Keys.Reading = () => _ = read.TrySetResult(Link.DialNow());   // why: while a dial runs this starts nothing and hands out its end
        var under = await read.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Ct);
        await under.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Ct);
        Rig.Keys.Reading = null;
    }

    internal Task UntilPhase(LinkPhase phase, int times = 1) => Until(() => Phases.Where(p => p == phase).Skip(times - 1).Any());

    /// <summary>Everything the link could have shown or sent that holds text: states, commands, stored values.</summary>
    internal string Everything() => string.Join('\n', Rig.Observer.Text, string.Join('\n', Transport.Commands), string.Join('\n', Rig.Secrets.Writes), string.Join('\n', Http.Calls));
}
