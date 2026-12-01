using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Makes the rows of the "/" field picker (#3033): the outputs of the trigger and of every step upstream of the edited one.</summary>
internal static class FieldPickerRows
{
    /// <summary>The rows: the trigger's output fields first, then each upstream step's, the step nearest the end of the node list first. A step with no outputs, or whose block is unknown, adds none.</summary>
    /// <param name="nodes">The workflow's nodes, in the order served.</param>
    /// <param name="upstream">The ids of the steps the edited one may read (the edited step itself is not among them).</param>
    /// <param name="groups">The block list.</param>
    /// <returns>The rows.</returns>
    internal static IReadOnlyList<FieldPickerRowViewModel> Build(IReadOnlyList<EditorNode> nodes, IReadOnlySet<string> upstream, IReadOnlyList<WorkflowBlockGroup> groups)
    {
        _ = (nodes, upstream, groups);
        throw new NotSupportedException();
    }
}
