using Aw.Kernel.Json;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Features.StopProcess;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.StopProcess;

/// <summary>Which sessions a stop of Sindri ends (issue 6025): by default none but the sandboxed ones.</summary>
public sealed class SessionsToEndTests
{
    private static readonly LaunchId _plain = LaunchId.For(new Guid(1, 0, 0, new byte[8]));
    private static readonly LaunchId _sandboxed = LaunchId.For(new Guid(2, 0, 0, new byte[8]));
    private static readonly LaunchId _over = LaunchId.For(new Guid(3, 0, 0, new byte[8]));
    private readonly ViewsHarness _v = new();
    private readonly LaunchLiveness _liveness = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SandboxSummary Sandbox => new(SandboxMechanism.Bubblewrap, "9f2c0a41d8e6", ["/work"], ["model"], NetworkMode.Enforce, InnerState.On, new SandboxLimitsSummary("12GiB", "400%", 2048),
        new SandboxCredentialsSummary(GithubCredentials.None), ModelLoginSource.OwnerCopy);

    private SessionsToEnd Subject() => new(_v.Views, _v.Slice.Profiles, _liveness);

    /// <summary>One live session without a sandbox, one live in a sandbox, and one that is over.</summary>
    private async Task Sessions()
    {
        await _v.Start(_plain);
        await _v.Start(_sandboxed, sandbox: Sandbox);
        await _v.Start(_over);
        await _v.End(launch: _over);
    }

    private async Task Profile(bool? keepOnStop)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Launch: new LaunchSettings(KeepOnStop: keepOnStop))).Value;
        _ = await _v.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Stop_leaves_an_unsandboxed_session_running()
    {
        await Sessions();

        var ending = await Subject().For(agents: false, Token);

        Assert.Equal([_sandboxed], ending);   // why: the sandbox's network runs through the process that stops
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Stop_with_agents_ends_every_live_session()
    {
        await Sessions();

        var ending = await Subject().For(agents: true, Token);

        Assert.Equal([_plain, _sandboxed], ending.Order());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task The_profile_key_keepOnStop_false_brings_the_old_stop_back(bool keepOnStop, int ended)
    {
        await Sessions();
        await Profile(keepOnStop);

        var ending = await Subject().For(agents: false, Token);

        Assert.Equal(ended, ending.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_view_to_read_a_stop_with_agents_ends_what_this_process_tracks()
    {
        _liveness.Beat(_plain, _v.Slice.Clock.GetUtcNow());   // the view was never opened: it can't be read

        Assert.Equal([_plain], await Subject().For(agents: true, Token));
        Assert.Empty(await Subject().For(agents: false, Token));
    }
}
