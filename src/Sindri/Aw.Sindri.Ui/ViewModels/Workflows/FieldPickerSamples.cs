using System.Text.Json;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Reads sample values for the "/" field picker's rows out of a run (#3033).</summary>
internal static class FieldPickerSamples
{
    private const int MaxLength = 60;

    /// <summary>Sets each row's sample from the run: the step's output field, or for the trigger the trigger node's output, else the run's trigger payload. A row the run holds nothing for keeps no sample.</summary>
    /// <param name="run">The run read.</param>
    /// <param name="rows">The rows to fill.</param>
    internal static void Fill(WorkflowRunView run, IEnumerable<FieldPickerRowViewModel> rows)
    {
        foreach (var row in rows)
        {
            row.SetSample(Find(run, row));
        }
    }

    private static string? Find(WorkflowRunView run, FieldPickerRowViewModel row)
    {
        var fromNode = run.Nodes.Where(n => string.Equals(n.Node, row.NodeId, StringComparison.Ordinal)).Select(n => Read(n.Output, row.Field)).FirstOrDefault(static v => v is not null);
        return fromNode ?? (row.Reference.StartsWith("trigger.", StringComparison.Ordinal) ? Read(run.Trigger, row.Field) : null);
    }

    // The field of an output object as one short line; null when the output is no object, lacks the field or holds null there.
    private static string? Read(JsonElement? output, string field)
    {
        if (output is not { ValueKind: JsonValueKind.Object } o || !o.TryGetProperty(field, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
        var line = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return line.Length > MaxLength ? string.Concat(line.AsSpan(0, MaxLength - 1), "…") : line;
    }
}
