using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

// The diff route's goldens (#2977).
internal static partial class WorkflowReadScenarios
{
    // GET /sindri/workflows/{slug}/diff on Morning check, whose revision 2 retitles and re-words the agent step and adds a notify step after it: the changes between 1 and 2, a revision against itself, a revision it lacks and a call with no ?from=.
    private static async Task<string> DiffRead(GoldenHost host, string scenario, (string Name, string Value)[] human, CancellationToken ct)
    {
        await Create(host, _morning, _morningSlug, "Morning check", activate: true, ct);
        _ = (await host.App.Services.GetRequiredService<IWorkflowStore>().Save(_morning, 1, RevisedSpec(), "session:golden", ct)).Value;
        var query = scenario switch
        {
            "same-revision" => "?from=2&to=2",
            "revision-not-found" => "?from=1&to=9",
            "revision-missing" => "?to=2",
            _ => "?from=1&to=2",
        };
        return await Ask(host, Get($"/sindri/workflows/{_morningSlug.Value}/diff{query}", human));
    }

    private static GraphSpec RevisedSpec() =>
        new(Version: 1, "Morning check", Description: "Checks the repos every morning", Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(NodeId.From("agent"), "run_agent", "Check the repos closely", new JsonObject { ["prompt"] = "Look for drift and stale branches" }),
                new GraphNode(NodeId.From("report"), "notify", "Tell the team", new JsonObject { ["title"] = "Drift report" }),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("agent")), new GraphEdge(NodeId.From("agent"), Output: null, NodeId.From("report"))]);
}
