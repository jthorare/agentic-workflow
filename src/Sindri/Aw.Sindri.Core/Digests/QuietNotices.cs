using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Digests;

/// <summary>
/// Which workflow notes stay quiet (issue 5255). An entry names one 'notify' node of one workflow, never a whole workflow: the same workflow may post another note that reports a problem,
/// and that one still shows. Only a note can be quiet; a failed run, a question and an approval raise their rows whatever the list says.
/// </summary>
public static class QuietNotices
{
    /// <summary>Whether <paramref name="entry"/> is a '&lt;workflow&gt;/&lt;notify node&gt;' entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>True for a workflow slug, '/' and a node id.</returns>
    public static bool IsEntry(string? entry)
    {
        var parts = (entry ?? string.Empty).Split('/');
        return parts.Length == 2 && WorkflowSlug.TryFrom(parts[0], out _) && NodeId.TryFrom(parts[1], out _);
    }

    /// <summary>Whether the note of <paramref name="node"/> in <paramref name="run"/> is opted in to quiet.</summary>
    /// <param name="quiet">The profile's 'digest.quiet' list, or null.</param>
    /// <param name="run">The run that posts the note.</param>
    /// <param name="node">The notify node.</param>
    /// <returns>True when the list names this workflow and node.</returns>
    public static bool Holds(IReadOnlyList<string>? quiet, WorkflowRunId run, NodeId node) =>
        quiet is { Count: > 0 } && quiet.Contains($"{run.Value[..run.Value.IndexOf('@', StringComparison.Ordinal)]}/{node.Value}", StringComparer.Ordinal);
}
