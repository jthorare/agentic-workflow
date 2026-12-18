using System.Net;
using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>HTTP route guards for Home decisions and versioned workflow answers (issue 5251): '?fence=1' fences a human decision read identically to a session, and 'ask' is forwarded through the answer route.</summary>
public sealed class HomeDecisionRouteTests
{
    private const string Fence = "<untrusted source=\"sindri:decision\">";
    private static readonly HomeRowId _decision = HomeRowId.From("need:meta:default/q7");

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owner_reads_a_decision_fenced_only_when_the_request_says_fence_1()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await HomeScenarios.Start("decision", ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = ItemScenarios.Human(host);
        var route = $"/sindri/home/rows/{_decision.PathSegment()}";

        var plain = await host.Http.Ask(Get(route, human));
        var piped = await host.Http.Ask(Get(route + "?fence=1", human));
        var session = await host.Http.Ask(Get(route, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (plain.Status, piped.Status));
        Assert.DoesNotContain(Fence, AskDecision(plain.Body), StringComparison.Ordinal);
        Assert.StartsWith(Fence, AskDecision(piped.Body), StringComparison.Ordinal);
        Assert.Equal(session.Body, piped.Body);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_answer_route_forwards_ask_so_a_stale_version_is_refused_with_SND_HOME_018()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await WorkflowRunScenarios.Start(ct);
        var runId = WorkflowRunId.Of(WorkflowSlug.From("morning-check"), 1, 9);
        var run = new WorkflowRun(runId, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, host.Now(), EndedAt: null);
        _ = (await host.App.Services.GetRequiredService<IWorkflowRunStore>().Insert(run, ct)).Value;
        var route = $"/sindri/workflow-runs/{Uri.EscapeDataString(runId.Value)}/nodes/ask/answer";

        var stale = await host.Http.Ask(Post(route, "{\"text\":\"yes\",\"ask\":999}", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        using var document = JsonDocument.Parse(stale.Body);
        Assert.Equal(SindriErrors.HomeAskSuperseded.Code, document.RootElement.GetProperty("title").GetString());
    }

    private static string AskDecision(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("ask").GetProperty("decision").GetString()!;   // why: a decision row always carries ask.decision
    }
}
