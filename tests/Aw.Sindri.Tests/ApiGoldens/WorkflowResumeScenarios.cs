using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The API goldens of POST /sindri/workflow-runs/{run}/nodes/{node}/resume (issue 5252).</summary>
internal static class WorkflowResumeScenarios
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, 1, 1);
    private static readonly NodeId _ask = NodeId.From("ask");
    public const string Slug = "workflow-runs-run-nodes-node-resume";

    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
    [
        (Slug, "resumed"),
        (Slug, "bad-id"),
        (Slug, "not-found"),
        (Slug, "version-mismatch"),
        (Slug, "session"),
    ];

    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    public static async Task<string> Body(GoldenHost host, string scenario, CancellationToken ct)
    {
        await ViewScenarios.CatchUp(host, ct);
        var human = Human(host.Token.Value);
        var route = $"/sindri/workflow-runs/{Uri.EscapeDataString(_run.Value)}/nodes/{_ask.Value}/resume";
        switch (scenario)
        {
            case "bad-id":
                return (await host.Http.Ask(Post("/sindri/workflow-runs/not-a-run/nodes/ask/resume", "{\"choice\":\"yes\",\"questionSequence\":1}", human))).Body;
            case "session":
                var asked = await Seed(host, ct);
                return (await host.Http.Ask(Post(route, $"{{\"choice\":\"yes\",\"questionSequence\":{asked.ToString(CultureInfo.InvariantCulture)},\"expectedAttempt\":1}}", ItemScenarios.Session("demo")))).Body;
            case "not-found":
                return (await host.Http.Ask(Post(route, "{\"choice\":\"yes\",\"questionSequence\":1}", human))).Body;
            case "version-mismatch":
                _ = await Seed(host, ct);
                return (await host.Http.Ask(Post(route, "{\"choice\":\"yes\",\"questionSequence\":999}", human))).Body;
            default:
                var qSeq = await Seed(host, ct);
                return (await host.Http.Ask(Post(route, $"{{\"choice\":\"yes\",\"questionSequence\":{qSeq.ToString(CultureInfo.InvariantCulture)},\"expectedAttempt\":1}}", human))).Body;
        }
    }

    private static async Task<long> Seed(GoldenHost host, CancellationToken ct)
    {
        var spec = new GraphSpec(Version: 1, Name: "Morning check", Description: null, Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(_ask, "ask_owner", Title: "Ship?", new JsonObject { ["question"] = "Ship?" }),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), "out", _ask)]);
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        _ = (await workflows.Create(_id, _slug, spec, "owner", ct)).Value;
        _ = (await workflows.Activate(_id, 1, ct)).Value;

        var runs = host.App.Services.GetRequiredService<IWorkflowRunStore>();
        _ = (await runs.Insert(new WorkflowRun(_run, _id, 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, host.Now(), EndedAt: null), ct)).Value;
        _ = (await runs.RecordNodeRun(new NodeRun(_run, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), ct)).Value;

        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var held = host.App.Services.GetRequiredService<HeldLease>();
        var events = host.App.Services.GetRequiredService<EventFactory>();
        var q = new WorkflowQuestionPayload(_run, _ask, "Ship?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow");
        var seq = (await ledger.Append(events.Entry(EventTypes.WorkflowQuestion, q, WorkflowResumeKeys.Question(_run, _ask, item: null)), held.Current!, ct)).Value.Sequence;
        await ViewScenarios.CatchUp(host, ct);
        return seq;
    }
}
