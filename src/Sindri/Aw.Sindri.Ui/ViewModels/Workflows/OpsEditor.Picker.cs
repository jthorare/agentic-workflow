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

        var rows = FieldPickerRows.Build(Nodes, upstream, Groups, RunsPerItem());
        return (rows, rows.Count == 0 ? Task.CompletedTask : FillSamples(rows));
    }

    // True when the step on show runs once per item of a for_each (the validator's LoopShape.Repeats: a body step or the collect). A new step placed after the for_each or after a body step joins the body; one placed after the collect does not.
    private bool RunsPerItem()
    {
        if (RunSpecRules.From(SpecRead) is not { } rules)
        {
            return false;
        }

        if (_pending is not { } pending)
        {
            return _selected is { } self && rules.ForEachOf(self) is not null;
        }

        return pending.After is { } after && (rules.IsForEach(after) || (rules.ForEachOf(after) is not null && !rules.IsCollect(after)));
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
