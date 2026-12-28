using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Validation;

/// <summary>
/// Finds a 'run_workflow' step whose call comes back to its own workflow (issue 6389); such a run is refused (SND-GRAPH-121). The check needs the workflow's slug, so
/// <see cref="GraphValidator"/> can't do it. It follows literal targets through the active revisions; a target that holds a reference is only known when the run starts.
/// </summary>
public static class CallLoops
{
    private const string Fix = "call a different workflow";

    /// <summary>The findings for <paramref name="spec"/> saved as <paramref name="slug"/>.</summary>
    /// <param name="slug">The workflow's slug.</param>
    /// <param name="spec">The revision to check.</param>
    /// <param name="workflows">The other workflows and their active revisions.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>One error for each step whose call comes back.</returns>
    public static async ValueTask<Result<IReadOnlyList<GraphFinding>>> Find(WorkflowSlug slug, GraphSpec spec, IWorkflowStore workflows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(workflows);
        var found = new List<GraphFinding>();
        var calls = Targets(spec).ToList();
        if (calls.Count == 0)
        {
            return Results.Success<IReadOnlyList<GraphFinding>>(found);
        }

        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        foreach (var (node, target) in calls)
        {
            var path = await PathBack(slug.Value, target, listed.Value, workflows, cancellationToken).ConfigureAwait(false);
            if (path.IsError)
            {
                return path.Error;
            }

            if (path.Value is { } chain)
            {
                found.Add(Found.At("GRAPH-CALL-001", node, "config.workflow", $"the workflow would start itself: {slug.Value} -> {chain}", Fix));
            }
        }

        return Results.Success<IReadOnlyList<GraphFinding>>(found);
    }

    /// <summary>For a graph file, which has no slug: warns when a step calls a workflow with the graph's own name.</summary>
    /// <param name="spec">The graph.</param>
    /// <returns>One warning for each such step.</returns>
    public static IReadOnlyList<GraphFinding> SameName(GraphSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return [.. Targets(spec).Where(c => string.Equals(c.Target, spec.Name, StringComparison.Ordinal))
            .Select(c => new GraphFinding("GRAPH-CALL-002", GraphSeverity.Warning, [c.Node], "config.workflow",
                $"'{c.Target}' is this graph's name: saved under that slug the workflow would start itself", Fix))];
    }

    private static IEnumerable<(string Node, string Target)> Targets(GraphSpec spec)
    {
        foreach (var node in spec.Nodes.Where(static n => string.Equals(n.Type, "run_workflow", StringComparison.Ordinal)))
        {
            if (node.Config["workflow"] is JsonValue value && value.TryGetValue<string>(out var target) && !target.Contains("{{", StringComparison.Ordinal))
            {
                yield return (node.Id.Value, target);
            }
        }
    }

    // breadth first from 'target'; the chain 'target -> … -> slug', or null when no active workflow leads back
    private static async ValueTask<Result<string?>> PathBack(string slug, string target, IReadOnlyList<WorkflowRecord> records, IWorkflowStore workflows, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<(string Slug, string Chain)>([(target, target)]);
        while (queue.TryDequeue(out var next))
        {
            if (string.Equals(next.Slug, slug, StringComparison.Ordinal))
            {
                return Results.Success<string?>(next.Chain);
            }

            if (!seen.Add(next.Slug) || records.FirstOrDefault(r => string.Equals(r.Slug.Value, next.Slug, StringComparison.Ordinal)) is not { ActiveRevision: { } active } record)
            {
                continue;
            }

            var revision = await workflows.GetRevision(record.Id, active, cancellationToken).ConfigureAwait(false);
            if (revision.IsError)
            {
                return revision.Error;
            }

            foreach (var (_, called) in Targets(revision.Value.Spec))
            {
                queue.Enqueue((called, next.Chain + " -> " + called));
            }
        }

        return Results.Success<string?>(value: null);
    }
}
