using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Interpolation;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Says who gave a step no repo (issue 7132): the step itself is written right, so naming its empty 'repo' setting helps nobody.</summary>
internal static class StepRepo
{
    /// <summary>Why the step has no repo when it takes one from elsewhere in the run.</summary>
    /// <param name="read">The step as the launch reads it.</param>
    /// <param name="node">The step.</param>
    /// <returns>The failure, naming the step that gave none; null when there is a repo, or when the step's own settings name none.</returns>
    internal static Error? Missing(AgentNodeRead read, NodeId node)
    {
        ArgumentNullException.ThrowIfNull(read);
        var written = Text(read.Spec.Nodes.FirstOrDefault(n => n.Id == node)?.Config["repo"]);
        return string.IsNullOrEmpty(Text(read.Config["repo"])) && written is not null && Template.References(written) is [var from, ..]
            ? SindriErrors.GraphBlockFailed.With($"{Giver(read.Spec, from.Split('.')[0])} gave no repo, so this step has none to work in.")
            : null;
    }

    private static string Giver(GraphSpec spec, string root) => root switch
    {
        "trigger" => "What started this run",
        "item" => "The list this step repeats over",
        _ => $"The step '{spec.Nodes.FirstOrDefault(n => string.Equals(n.Id.Value, root, StringComparison.Ordinal))?.Title ?? root}'",
    };

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
