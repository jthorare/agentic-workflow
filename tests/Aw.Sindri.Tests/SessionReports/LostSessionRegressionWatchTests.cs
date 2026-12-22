using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The watch's last read after a session is lost: the launch's marker files are gone by then. A real result file in a temp directory, so the integration lane.</summary>
[Lane(TestLane.Integration)]
public sealed class LostSessionRegressionWatchTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("aw-lost-watch-").FullName;
    private readonly SessionHarness _s = new();
    private readonly FakeAgentSessions _sessions = new();
    private int _polls;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task A_result_older_than_the_last_prompt_is_not_accepted_after_the_lost_sessions_markers_are_deleted()
    {
        var ct = TestContext.Current.CancellationToken;
        var launch = A.FirstLaunchId;
        await _s.Started(run: "pr-review@1:1", node: "skill");
        var path = SkillLaunchEnv.ResultFileOf(_directory, launch);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("""{"skill":"review","waiting":"which base branch?"}"""), ct);
        File.SetLastWriteTimeUtc(path, _s.Now.AddMinutes(-5).UtcDateTime);
        var watching = new SkillNodeWatching(_sessions, _s.Files, new AgentLaunchRecorder(_s.Views.Slice.Store, _s.Views.Slice.Held, _s.Views.Slice.Events, _s.Liveness, _s.Views.Slice.Clock),
            new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), _s.Views.Slice.Clock);
        var watch = new SkillWatch(launch.Value, ItemId.From("ITM-00000000000000000000000000000001"), "review", SkillFixtures.Review, _directory, _s.Now.AddMinutes(-10));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10), TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);

        _s.Files.Prompt(launch, _s.Now.AddMinutes(-1));
        var watched = watching.Watch(watch, () => Interlocked.Increment(ref _polls), stop.Token);
        while (Volatile.Read(ref _polls) < 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, stop.Token);
        }

        _s.Files.Forget(launch);   // what 'session.ended' does
        _sessions.End(launch, SessionEndReason.Lost, exitCode: null);
        var ended = await watched;

        Assert.Null(ended.Outcome);
        Assert.Equal("The result predates the latest prompt", ended.LostDetail);
    }
}
