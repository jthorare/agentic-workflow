using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Reads sample values for the "/" field picker's rows out of a run (#3033).</summary>
internal static class FieldPickerSamples
{
    /// <summary>Sets each row's sample from the run: the step's output field, or for the trigger the trigger node's output, else the run's trigger payload. A row the run holds nothing for keeps no sample.</summary>
    /// <param name="run">The run read.</param>
    /// <param name="rows">The rows to fill.</param>
    internal static void Fill(WorkflowRunView run, IEnumerable<FieldPickerRowViewModel> rows)
    {
        _ = (run, rows);
        throw new NotSupportedException();
    }
}
