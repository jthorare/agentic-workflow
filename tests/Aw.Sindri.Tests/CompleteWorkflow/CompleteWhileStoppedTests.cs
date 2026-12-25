using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Workflow.Engine;
using Aw.Sindri.Features.CompleteStep;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.CompleteWorkflow;

/// <summary>
/// An agent of a workflow step reports while Sindri is stopped (issue 6716). A clean stop removes the endpoint record, so the command does not start Sindri: it keeps the result in the
/// launch's output folder, where the next start finds it. A record that is still there means a crash, and the command starts Sindri as before.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class CompleteWhileStoppedTests : IDisposable
{
    private const string Run = "drift@1:1";
    private static readonly ControlEndpoint _endpoint = new(new Uri("http://127.0.0.1:7410"), 42, 3);
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(_endpoint, new Ping(42, 3));
    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryEndpointFile _record = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aw-6716-" + Path.GetRandomFileName());
    private readonly string _runDirectory;
    private readonly string _result;
    private int _starts;

    public CompleteWhileStoppedTests()
    {
        _runDirectory = Path.Combine(_root, "run");
        _ = Directory.CreateDirectory(_runDirectory);
        _result = Path.Combine(_root, "elsewhere.txt");   // why: '--output' takes any file, not only one in the output folder
        File.WriteAllText(_result, "all good");
    }

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(_runDirectory, ".sindri-out");

    private static RoutedApi Api() => new RoutedApi().OnPost($"/sindri/workflow/instances/{Uri.EscapeDataString(Run)}/runs/{Uri.EscapeDataString("2.1")}/complete", HttpStatusCode.OK,
        new CompleteStepResponse("-> agent done", CommandNonce.From(new string('a', 32)), AlreadyApplied: false));

    private async Task<int> Complete(RoutedApi api, bool launched = true, bool outputs = true)
    {
        var client = new ControlPlaneClient(_probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null)), handler: api);
        var desk = new RecipeDesk(client, TextReader.Null, Start, launched ? Environment : null);
        await using var services = new ServiceCollection().AddSingleton<TimeProvider>(_clock).AddSingleton<IEndpointFile>(_record).BuildServiceProvider();
        string[] args = [Run, "--run", "2.1", "--outcome", "done", .. outputs ? (string[])["--output", "fact:summary=" + _result] : [], "--nonce", new string('a', 32)];
        return await CompleteCommand.Run(args, desk, services, new Output(_out, _error, SliceHarness.Json), Token);
    }

    // The CLI's start rule: Sindri is up once this returns.
    private Task<Kernel.Error?> Start(CancellationToken cancellationToken)
    {
        _starts++;
        return Task.FromResult((Kernel.Error?)null);
    }

    private string? Environment(string name) => name switch
    {
        "AW_SINDRI_LAUNCH_SECRET" => "a-secret",
        "AW_SINDRI_RUN_DIR" => _runDirectory,
        _ => null,
    };

    [Fact]
    public async Task An_agents_report_leaves_a_stopped_Sindri_stopped_and_keeps_the_result()
    {
        var api = Api();

        var code = await Complete(api);

        Assert.Equal(0, code);
        Assert.Equal(0, _starts);
        Assert.Empty(api.Calls);
        Assert.Equal("all good", await File.ReadAllTextAsync(Path.Combine(Folder, "summary"), Token));
        Assert.Contains("report again only if Sindri asks", _out.ToString() + _error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_next_start_reads_the_kept_result_as_the_steps_report()
    {
        _ = await Complete(Api());

        var recovered = await Recover();

        Assert.Null(recovered.Reason);
        Assert.True(recovered.Reported);
        Assert.NotNull(recovered.Outputs);
        Assert.Equal("all good", JsonNode.Parse(recovered.Outputs)!["summary"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // why: it sat idle or was lost, so nothing says it finished; the step fails and names the folder, or the agent is asked again
    public async Task A_kept_report_without_outputs_counts_only_when_the_session_finished(bool finished)
    {
        var code = await Complete(Api(), outputs: false);

        var recovered = await Recover("{}", finished);

        Assert.Equal((0, 0), (code, _starts));
        Assert.True(File.Exists(Path.Combine(Folder, AgentRecovery.ReportedMarker)));
        Assert.Equal(finished ? "{}" : null, recovered.Outputs);
        Assert.Equal(finished, recovered.Reason is null);
    }

    [Fact]
    public async Task After_a_crash_the_report_starts_Sindri_and_is_sent()
    {
        _ = await _record.Write(_endpoint, Token);   // a crash leaves the record behind
        var api = Api();

        var code = await Complete(api);

        Assert.Equal(0, code);
        Assert.Equal(1, _starts);
        _ = Assert.Single(api.Calls, static c => c.Method == "POST");
        Assert.False(Directory.Exists(Folder));   // sent, so nothing is kept that a later start could read again
    }

    [Fact]
    public async Task A_result_that_cannot_be_kept_is_said_and_starts_Sindri_so_it_is_not_lost()
    {
        await File.WriteAllTextAsync(Folder, "a file where the folder has to be", Token);
        var api = Api();

        var code = await Complete(api);

        Assert.Equal(0, code);
        Assert.Equal(1, _starts);
        _ = Assert.Single(api.Calls, static c => c.Method == "POST");
        Assert.Contains("could not be kept", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_persons_report_still_starts_a_stopped_Sindri()
    {
        var api = Api();

        var code = await Complete(api, launched: false);

        Assert.Equal(0, code);
        Assert.Equal(1, _starts);
        _ = Assert.Single(api.Calls, static c => c.Method == "POST");
    }

    private async Task<AgentNodeRecovered> Recover(string outputs = """{"summary":"string"}""", bool finished = false)
    {
        var workflows = new InMemoryWorkflowStore(_clock);
        var runs = new InMemoryWorkflowRunStore(_clock);
        var workflow = WorkflowId.From("WF-00000000000000000000000000000001");
        var agent = NodeId.From("agent");
        var config = new JsonObject { ["repo"] = "web", ["prompt"] = "check it", ["outputs"] = JsonNode.Parse(outputs) };
        var spec = new GraphSpec(Version: 1, "Drift", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), new GraphNode(agent, "run_agent", Title: null, config, OnFailure: null)],
            [new GraphEdge(NodeId.From("start"), Output: null, agent)]);
        _ = (await workflows.Create(workflow, WorkflowSlug.From("drift"), spec, "owner", Token)).Value;
        var run = WorkflowRunId.From(Run);
        _ = (await runs.Insert(new WorkflowRun(run, workflow, 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null), Token)).Value;
        return await new AgentNodeRecovering(runs, workflows, new DiskStepOutputs()).Recover(new AgentNodeRecover(new AgentNodeRef(run, agent, 0), "/work/web", _runDirectory, Finished: finished), Token);
    }
}
