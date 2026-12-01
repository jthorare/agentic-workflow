namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The workflow editor's logic (<see cref="OpsEditor"/>, continued): the rows of the "/" field picker (#3033).</summary>
internal sealed partial class OpsEditor
{
    /// <summary>The id of the workflow's newest run, whose outputs give the picker its sample values; the page sets it. Null when the workflow never ran.</summary>
    internal Func<string?> LastRunId { get; set; } = static () => null;

    /// <summary>Makes the picker's rows for the form on show (the selected step, or the new step being filled in) and starts reading the last run's values into them.</summary>
    /// <returns>The rows, with names and types at once, and a task that completes when the values are filled in (or there are none to read).</returns>
    internal (IReadOnlyList<FieldPickerRowViewModel> Rows, Task Filled) OpenPicker()
    {
        var upstream = new HashSet<string>(Upstream(_pending is { } pending ? pending.After : _selected), StringComparer.Ordinal);
        if (_pending is null && _selected is { } self)
        {
            _ = upstream.Remove(self);   // a step reads what runs before it, never its own outputs
        }

        var rows = FieldPickerRows.Build(Nodes, upstream, Groups);
        return (rows, rows.Count == 0 ? Task.CompletedTask : FillSamples(rows));
    }

    private async Task FillSamples(IReadOnlyList<FieldPickerRowViewModel> rows)
    {
        if (_url is not { } url || LastRunId() is not { } run)
        {
            return;
        }

        var read = await api.WorkflowRun(url, run, CancellationToken.None).ConfigureAwait(true);
        if (read.IsSuccess)
        {
            FieldPickerSamples.Fill(read.Value, rows);
        }
    }
}
