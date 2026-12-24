using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The sign-in copies a crash left behind (#6231).</summary>
[Lane(TestLane.Unit)]
public sealed class LoginCopySweepTests
{
    private readonly SessionHarness _s = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_dead_launchs_sign_in_copy_goes_and_a_live_ones_stays()
    {
        await _s.Started();
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var claude = AgentId.From("claude-code");
        var dead = (await source.Prepare(claude, LaunchId.From("LCH-" + new string('0', 31) + "9"), Token)).Value.Handle;
        var live = (await source.Prepare(claude, A.FirstLaunchId, Token)).Value.Handle;
        var sweep = new LoginCopySweep([source], new LaunchViews(_s.Views.Views), _s.Views.Progress);
        home.Clock.Advance(TimeSpan.FromMinutes(3));

        var removed = await sweep.Sweep(Token);

        Assert.Equal(1, removed);
        Assert.False(File.Exists(dead.Value + "/.credentials.json"));
        Assert.True(File.Exists(live.Value + "/.credentials.json"));
    }

    [Fact]
    public async Task Nothing_is_removed_while_the_views_are_behind()
    {
        await _s.Started();
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var dead = (await source.Prepare(AgentId.From("claude-code"), LaunchId.From("LCH-" + new string('0', 31) + "9"), Token)).Value.Handle;
        home.Clock.Advance(TimeSpan.FromMinutes(3));
        _s.Views.Publish(stalledAt: 1);

        var removed = await new LoginCopySweep([source], new LaunchViews(_s.Views.Views), _s.Views.Progress).Sweep(Token);

        Assert.Equal(0, removed);
        Assert.True(File.Exists(dead.Value + "/.credentials.json"));
    }
}
