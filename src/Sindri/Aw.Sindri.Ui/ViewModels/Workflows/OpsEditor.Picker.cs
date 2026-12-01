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
        _ = Nodes;
        throw new NotSupportedException();
    }
}
