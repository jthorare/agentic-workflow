using System.Globalization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.NeedsYou;

/// <summary>What the needs-you row id of a workflow question names.</summary>
/// <param name="Run">The run that asks.</param>
/// <param name="Workflow">Its workflow.</param>
/// <param name="Node">The node that asks.</param>
/// <param name="Item">The item's position inside a loop, or null.</param>
public sealed record WorkflowQuestionRef(WorkflowRunId Run, WorkflowSlug Workflow, NodeId Node, int? Item)
{
    private const string Prefix = "question:";

    /// <summary>Reads 'question:&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;:&lt;node&gt;' and ':&lt;item&gt;' inside a loop.</summary>
    /// <param name="row">The needs-you row's id, as text.</param>
    /// <returns>What it names, or null for a row id of another shape.</returns>
    public static WorkflowQuestionRef? Of(string row)
    {
        var parts = row.StartsWith(Prefix, StringComparison.Ordinal) ? row[Prefix.Length..].Split(':') : [];
        var at = parts.Length is 3 or 4 ? parts[0].IndexOf('@', StringComparison.Ordinal) : -1;
        if (at <= 0
            || !WorkflowRunId.TryFrom($"{parts[0]}:{parts[1]}", out var run)
            || !WorkflowSlug.TryFrom(parts[0][..at], out var workflow)
            || !NodeId.TryFrom(parts[2], out var node))
        {
            return null;
        }

        if (parts.Length == 3)
        {
            return new WorkflowQuestionRef(run, workflow, node, Item: null);
        }

        return int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var item) ? new WorkflowQuestionRef(run, workflow, node, item) : null;
    }
}
