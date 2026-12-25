using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A whole step through a stop and a start of Sindri (issue 6716): the real 'workflow complete' runs while the worker is gone, and the real recovery reads what it kept once a new worker is up.</summary>
[Lane(TestLane.Integration)]
public sealed class ReportWhileStoppedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aw-6716-" + Path.GetRandomFileName());
    private int _starts;

    public ReportWhileStoppedTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_root, "run"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_report_made_while_Sindri_was_stopped_ends_the_step_once_after_the_start(bool outputs)
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartToRestartAsync(runtime);
        var recovering = new AgentNodeRecovering(rig.Runs, rig.Workflows, new DiskStepOutputs());
        runtime.RecoverWith = (recover, ct) => recovering.Recover(recover with { RunDirectory = Path.Combine(_root, "run") }, ct);
        var run = await AgentNodeRig.Start(rig, outputs ? """{"summary":"string"}""" : "{}");
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await rig.StopWorker();
        var code = await Complete(run, outputs);
        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        rig.StartWorker();
        var final = await rig.Final(run, TimeSpan.FromSeconds(60));
        var late = await rig.Control.Report(run, new AgentNodeReport(AgentNodeRig.Agent, 0, """{"summary":"a second one"}""", Human: false), Token);

        Assert.Equal((0, 0), (code, _starts));
        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.True(late.IsError);
        Assert.Equal((1, 1, 1), (runtime.Launches.Count, runtime.Recovers, runtime.Closes.Count));
        var output = JsonNode.Parse((await AgentNodeRig.Row(rig, run)).Output!)!;
        Assert.Equal(outputs ? "all good" : null, output["summary"]?.GetValue<string>());
    }

    private async Task<int> Complete(WorkflowRunId run, bool outputs)
    {
        var result = Path.Combine(_root, "result.txt");
        await File.WriteAllTextAsync(result, "all good", Token);
        using var refuses = new Refuses();
        var client = new ControlPlaneClient(FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3)), SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null)), handler: refuses);
        var desk = new RecipeDesk(client, TextReader.Null, _ =>
        {
            _starts++;
            return Task.FromResult((Kernel.Error?)null);
        }, name => name switch { "AW_SINDRI_LAUNCH_SECRET" => "a-secret", "AW_SINDRI_RUN_DIR" => Path.Combine(_root, "run"), _ => null });
        await using var services = new ServiceCollection().AddSingleton(TimeProvider.System).AddSingleton<IEndpointFile>(new InMemoryEndpointFile()).BuildServiceProvider();
        await using var text = new StringWriter();
        string[] args = [run.Value, "--run", "2.1", "--outcome", "done", .. outputs ? (string[])["--output", "fact:summary=" + result] : [], "--nonce", new string('a', 32)];
        return await CompleteCommand.Run(args, desk, services, new Output(text, text, SliceHarness.Json), Token);
    }

    // why: a stopped Sindri answers nothing, so any call is a mistake the exit code shows
    private sealed class Refuses : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
    }
}
