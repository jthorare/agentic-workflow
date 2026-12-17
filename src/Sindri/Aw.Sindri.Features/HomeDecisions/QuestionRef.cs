using System.Globalization;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>What the needs-you row id of a workflow question names.</summary>
/// <param name="Run">The run that asks.</param>
/// <param name="Workflow">Its workflow.</param>
/// <param name="Node">The node that asks.</param>
/// <param name="Item">The item's position inside a loop, or null.</param>
internal sealed record QuestionRef(string Run, string Workflow, string Node, int? Item)
{
    private const string Prefix = "question:";

    /// <summary>Reads 'question:&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;:&lt;node&gt;' and ':&lt;item&gt;' inside a loop.</summary>
    /// <param name="rowId">The needs-you row's id.</param>
    /// <returns>What it names, or null for a row id of another shape.</returns>
    internal static QuestionRef? Of(string rowId)
    {
        var parts = rowId.StartsWith(Prefix, StringComparison.Ordinal) ? rowId[Prefix.Length..].Split(':') : [];
        var at = parts.Length is 3 or 4 ? parts[0].IndexOf('@', StringComparison.Ordinal) : -1;
        if (at <= 0)
        {
            return null;
        }

        var run = $"{parts[0]}:{parts[1]}";
        if (parts.Length == 3)
        {
            return new QuestionRef(run, parts[0][..at], parts[2], Item: null);
        }

        return int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var item) ? new QuestionRef(run, parts[0][..at], parts[2], item) : null;
    }
}
