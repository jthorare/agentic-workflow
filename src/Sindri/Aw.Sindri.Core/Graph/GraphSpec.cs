using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph;

/// <summary>A workflow as a JSON document (issue 2258, Part 2 "The spec"): what a revision stores and what 'sindri wf validate' reads.</summary>
/// <param name="Version">The spec format's version, 1.</param>
/// <param name="Name">The workflow's name for people.</param>
/// <param name="Description">What it is for, or null.</param>
/// <param name="Concurrency">How its runs overlap, such as 'one-per-workflow', or null for the default.</param>
/// <param name="Resources">Its resources, or null.</param>
/// <param name="Nodes">The nodes, in the order the author wrote them (the order findings and cycle paths follow).</param>
/// <param name="Edges">The edges, in the order the author wrote them.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GraphSpec(
    int Version,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Concurrency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GraphResources? Resources,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges)
{
    /// <summary>Gets the run's token budget (#3805), or null: a run then takes the profile's 'workflow.budget.tokens', and with neither it has no cap.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GraphBudget? Budget { get; init; }

    /// <summary>
    /// Gets how many runs of a 'queue' workflow may work at the same time, a whole number above 0, or null: then one, and a run waiting for a person's answer keeps its place.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxRuns { get; init; }

    /// <summary>
    /// Gets the node whose output is the run's result, what 'run_workflow' and 'workflow_result' read (#3807), or null: then the result is what the nodes no edge leaves gave.
    /// The result is kept up to 64 KB on its own; a larger one is stored as a marker, never as null.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeId? Result { get; init; }

    /// <summary>The nodes no edge leaves, in spec order: the run's result when <see cref="Result"/> names none.</summary>
    /// <returns>The ids.</returns>
    public IReadOnlyList<NodeId> EndNodes()
    {
        var left = Edges.Select(static e => e.From).ToHashSet();
        return [.. Nodes.Where(n => !left.Contains(n.Id)).Select(static n => n.Id)];
    }

    /// <summary>The one node whose output is a run's result: <see cref="Result"/>, else the only end node.</summary>
    /// <returns>The id, or null when the graph ends in several nodes and names none.</returns>
    public NodeId? SingleResult() => Result ?? (EndNodes() is [var only] ? only : null);
}
