using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The sign-in copies a crash left behind (#6231).</summary>
[Lane(TestLane.Unit)]
public sealed class LoginCopySweepTests
{
    private readonly SessionHarness _s = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_a_launch_Sindri_knows_as_over_loses_its_copy()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var ended = Launch('7');
        var requested = Launch('8');
        await _s.Started();
        await _s.Started(ended);
        await _s.Views.End(SessionEndReason.Exit, ended);
        await _s.Views.Request(requested, AgentId.From("claude-code"));
        var gone = await Copy(source, ended);
        var live = await Copy(source, A.FirstLaunchId);
        var starting = await Copy(source, requested);
        var unknown = await Copy(source, Launch('9'));
        home.Clock.Advance(TimeSpan.FromMinutes(3));

        var removed = await new LoginCopySweep([source], new LaunchViews(_s.Views.Views), _s.Views.Progress, _s.Views.Slice.Clock).Sweep(Token);

        Assert.Equal(1, removed);
        Assert.False(File.Exists(gone + "/.credentials.json"));
        Assert.All((string[])[live, starting, unknown], kept => Assert.True(File.Exists(kept + "/.credentials.json"), kept));
    }

    [Fact]
    public async Task A_lost_agent_keeps_its_copy_while_it_can_be_brought_back()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        await _s.Started();
        await _s.Views.End(SessionEndReason.Lost, A.FirstLaunchId);
        var copy = await Copy(source, A.FirstLaunchId);
        home.Clock.Advance(TimeSpan.FromMinutes(3));
        var sweep = new LoginCopySweep([source], new LaunchViews(_s.Views.Views), _s.Views.Progress, _s.Views.Slice.Clock);

        Assert.Equal(0, await sweep.Sweep(Token));
        Assert.True(File.Exists(copy + "/.credentials.json"));

        _s.Views.Slice.Clock.Advance(LaunchRules.Lease);

        Assert.Equal(1, await sweep.Sweep(Token));
        Assert.False(File.Exists(copy + "/.credentials.json"));
    }

    private static LaunchId Launch(char last) => LaunchId.From("LCH-" + new string('0', 31) + last);

    private static async Task<string> Copy(OwnerCopyCredentialSource source, LaunchId launch) =>
        (await source.Prepare(AgentId.From("claude-code"), launch, Token)).Value.Handle.Value;

    [Fact]
    public async Task Nothing_is_removed_while_the_views_are_behind()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        await _s.Started(Launch('1'));
        await _s.Views.End(SessionEndReason.Exit, Launch('1'));
        var dead = await Copy(source, Launch('1'));
        home.Clock.Advance(TimeSpan.FromMinutes(3));
        _s.Views.Publish(stalledAt: 1);

        var removed = await new LoginCopySweep([source], new LaunchViews(_s.Views.Views), _s.Views.Progress, _s.Views.Slice.Clock).Sweep(Token);

        Assert.Equal(0, removed);
        Assert.True(File.Exists(dead + "/.credentials.json"));
    }
}
