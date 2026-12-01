using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Diff;
using Aw.Sindri.Features.DiffWorkflow;

namespace Aw.Sindri.Host.Commands;

/// <summary>The words 'sindri wf diff' prints: a line for each step and edge that changes, and under a changed step a line for each setting, old to new.</summary>
internal static class WfDiffText
{
    internal static string Of(DiffWorkflowResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var diff = answer.Diff;
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{answer.Slug.Value}  r{answer.From} -> r{answer.To}\n");
        if (diff.IsEmpty)
        {
            return text.Append("No difference.\n").ToString();
        }

        foreach (var node in diff.NodesAdded)
        {
            _ = text.Append("+ step ").Append(Step(node.Id.Value, node.Kind, node.Title)).Append('\n');
        }

        foreach (var node in diff.NodesRemoved)
        {
            _ = text.Append("- step ").Append(Step(node.Id.Value, node.Kind, node.Title)).Append('\n');
        }

        foreach (var node in diff.NodesChanged)
        {
            _ = text.Append("~ step ").Append(Step(node.Id.Value, node.Kind, node.Title)).Append('\n');
            foreach (var field in node.Fields)
            {
                _ = text.Append("    ").Append(field.Caption).Append(": ").Append(field.Old ?? "(none)").Append(" -> ").Append(field.New ?? "(none)").Append('\n');
            }
        }

        foreach (var edge in diff.EdgesAdded)
        {
            _ = text.Append("+ edge ").Append(Edge(edge)).Append('\n');
        }

        foreach (var edge in diff.EdgesRemoved)
        {
            _ = text.Append("- edge ").Append(Edge(edge)).Append('\n');
        }

        return text.ToString();
    }

    private static string Step(string id, string kind, string? title) => $"{id}  {kind}{(string.IsNullOrEmpty(title) ? string.Empty : "  " + title)}";

    private static string Edge(GraphEdge edge) => $"{edge.From.Value} -> {edge.To.Value}{(string.IsNullOrEmpty(edge.Output) ? string.Empty : " (" + edge.Output + ")")}";
}
