using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Confinement;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.Sandbox.Launch;
using Aw.Sindri.Tests.SessionReports;
using Temporalio.Converters;

namespace Aw.Sindri.Tests.Skills;

/// <summary>Serve restarts while a 'run_skill' step runs (issue 4967): the launch is asked for again, the launcher answers with the session that is already running, and the watch still bounds the result's paths.</summary>
[Lane(TestLane.Integration)]
public sealed class SkillResultReattachTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-skill-reattach-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task A_watch_made_for_a_session_already_running_still_refuses_a_path_outside_the_launchs_folders()
    {
        var config = new JsonObject { ["skill"] = "review", ["repo"] = "web", ["timeout"] = "1h", ["inputs"] = new JsonObject { ["pr"] = "7" } };
        var folders = new SandboxSkillResultFolders(new SandboxLaunchStagesTests.StubInputs(_root));
        var (_, launching, launcher, runId, nodeId) = await WorkflowPushApprovalTests.Setup(
            new GraphNode(NodeId.From("skill"), "run_skill", Title: null, config, OnFailure: null), repoAllowPush: null, WorkflowRunMode.Live, folders: folders);
        launcher.RunDirectory = Directory.CreateDirectory(Path.Combine(_root, "run")).FullName;
        var node = new AgentNodeRef(runId, nodeId, ItemIndex: 0);
        _ = await launching.Launch(node, Token);

        var again = await launching.Launch(node, Token);   // serve restarted before the first answer was recorded

        Assert.Equal(1, launcher.SessionCount);
        Assert.NotNull(again.Watch);
        var recorded = DataConverter.Default.PayloadConverter.ToValue<SkillWatch>(DataConverter.Default.PayloadConverter.ToPayload(again.Watch));
        var ended = await WatchToTheEnd(recorded, Outside());
        Assert.Contains("which is outside", ended.Failure, StringComparison.Ordinal);
    }

    private string Outside()
    {
        var path = Path.Combine(_root, "elsewhere.json");
        File.WriteAllText(path, "findings");
        return path;
    }

    private static async Task<SkillNodeEnded> WatchToTheEnd(SkillWatch watch, string named)
    {
        var id = LaunchId.From(watch.Launch);
        var file = SkillLaunchEnv.ResultFileOf(watch.RunDirectory, id);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes($$"""{"skill":"review","verdict":"PASS","review_file":"{{named}}"}"""), Token);
        File.SetLastWriteTimeUtc(file, watch.Started.AddMinutes(1).UtcDateTime);
        var harness = new SessionHarness();
        var sessions = new FakeAgentSessions();
        sessions.End(id, SessionEndReason.Exit, exitCode: 0);
        var recorder = new AgentLaunchRecorder(harness.Views.Slice.Store, harness.Views.Slice.Held, harness.Views.Slice.Events, harness.Liveness, harness.Views.Slice.Clock);
        var watching = new SkillNodeWatching(sessions, harness.Files, recorder, new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), harness.Views.Slice.Clock);
        return await watching.Watch(watch, static () => { }, Token);
    }
}
