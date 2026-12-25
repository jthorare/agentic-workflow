using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// 'sindri stop --agents' ends every session of this home (issue 6025), also one that no view shows yet and one in the middle of its start, leaves what is not this home's launch, and names
/// what it could not end.
/// </summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LauncherStopEveryTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-launcher-stop-every-").FullName;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeSessionHost _host = new() { AnswersPresence = true };

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Launcher Make(ISessionHost? host = null) =>
        new(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host ?? _host, new FakeTerminalViewer(), new LauncherOptions(_home), _clock) { ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null) });

    private LaunchRequest Step(int n = 1) =>
        A.LaunchRequest().InDirectory(_home).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "agent"))).Build() with { Launch = LaunchId.For(new Guid(n, 0, 0, new byte[8])) };

    [Fact]
    public async Task It_ends_a_session_that_no_view_shows_and_this_process_did_not_start()
    {
        var launch = Step();
        Expect.True(await Make().Launch(launch, Token) is StartedLaunch);

        var left = await Make().StopEvery([], Token);   // a new launcher, and the caller's view names nothing

        Assert.Empty(left);
        Expect.Equal(0, _host.LiveCount);
    }

    [Fact]
    public async Task It_waits_for_a_launch_in_the_middle_of_its_start_and_ends_it()
    {
        var host = new BlockingHost(_host);
        var launcher = Make(host);
        var launching = launcher.Launch(Step(), Token).AsTask();
        await host.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);

        var stopping = launcher.StopEvery([], Token).AsTask();
        await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
        var early = stopping.IsCompleted;
        host.Release.SetResult();   // the host's start finishes now
        _ = await launching.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
        var left = await stopping.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);

        Assert.False(early);   // it did not answer while the session was being made
        Assert.Empty(left);
        Expect.Equal(0, _host.LiveCount);
    }

    [Fact]
    public async Task It_leaves_a_session_that_is_not_a_launch_of_this_home()
    {
        var other = LaunchId.For(new Guid(9, 0, 0, new byte[8]));   // a launch of another home: no secret file here
        foreach (var name in new[] { "mine", LaunchSessionName.For(other) })
        {
            _ = await _host.Start(new HostSession(name, _home, ["sleep", "60"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(5), Token);
        }

        Expect.True(await Make().Launch(Step(), Token) is StartedLaunch);   // this home's own launch, so its secrets folder is there

        var left = await Make().StopEvery([], Token);

        Assert.Empty(left);
        Expect.Equal(2, _host.LiveCount);   // the own launch ended, the other two stay
    }

    [Fact]
    public async Task It_names_the_session_it_could_not_end()
    {
        var host = new BlockingHost(_host) { StopFails = true };
        host.Release.SetResult();
        var launcher = Make(host);
        var launch = Step();
        Expect.True(await launcher.Launch(launch, Token) is StartedLaunch);

        var left = await launcher.StopEvery([launch.Launch], Token);

        Expect.Sequence([(launch.Launch, true)], left);
        Expect.Equal(1, _host.LiveCount);
    }

    [Fact]
    public async Task It_names_a_session_as_not_checked_when_the_host_does_not_answer()
    {
        var host = new BlockingHost(_host) { StopFails = true, NoAnswer = true };   // tmux times out on every call
        host.Release.SetResult();
        var launcher = Make(host);
        var launch = Step();
        Expect.True(await launcher.Launch(launch, Token) is StartedLaunch);

        var left = await launcher.StopEvery([launch.Launch], Token);

        Expect.Sequence([(launch.Launch, false)], left);   // not ended, and not called ended
    }

    [Fact]
    public async Task It_ends_a_launch_that_is_recorded_as_lost_while_its_session_still_runs()
    {
        var launch = Step();
        Expect.True(await Make().Launch(launch, Token) is StartedLaunch);
        var secrets = new LauncherOptions(_home).SecretsDirectory;
        File.Move(Path.Combine(secrets, launch.Launch.Value + ".hash"), Path.Combine(secrets, launch.Launch.Value + ".lost"));   // what recording it as lost does to its secret

        var left = await Make().StopEvery([], Token);   // a new serve: nothing tracked, and the view no longer calls it live

        Assert.Empty(left);
        Expect.Equal(0, _host.LiveCount);
    }
}
