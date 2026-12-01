using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Makes the rows of the "/" field picker (#3033): the outputs of the trigger and of every step upstream of the edited one.</summary>
internal static class FieldPickerRows
{
    /// <summary>The rows: the trigger's output fields first, then each upstream step's, the step nearest the end of the node list first. A step with no outputs, or whose block is unknown, adds none.</summary>
    /// <param name="nodes">The workflow's nodes, in the order served.</param>
    /// <param name="upstream">The ids of the steps the edited one may read (the edited step itself is not among them).</param>
    /// <param name="groups">The block list.</param>
    /// <param name="inLoop">True when the edited step runs once per item of a for_each: its rows then start with item, itemIndex and the workflow's fields.</param>
    /// <returns>The rows.</returns>
    internal static IReadOnlyList<FieldPickerRowViewModel> Build(IReadOnlyList<EditorNode> nodes, IReadOnlySet<string> upstream, IReadOnlyList<WorkflowBlockGroup> groups, bool inLoop = false)
    {
        var blocks = groups.SelectMany(static g => g.Blocks).ToList();
        List<FieldPickerRowViewModel> trigger = [];
        List<FieldPickerRowViewModel> steps = [];
        foreach (var node in nodes.Reverse())
        {
            if (!upstream.Contains(node.Id) || blocks.Find(b => string.Equals(b.Type, node.Type, StringComparison.Ordinal)) is not { } block)
            {
                continue;
            }

            var title = node.Title is { Length: > 0 } own ? own : block.Title;
            var (root, into) = block.IsTrigger ? ("trigger", trigger) : (node.Id, steps);   // a reference reads the trigger as "trigger", whatever its id
            foreach (var (name, type) in block.Outputs)
            {
                into.Add(new FieldPickerRowViewModel(node.Id, title, root, name.TrimEnd('?'), type));
            }
        }

        return [.. LoopRows(inLoop), .. trigger, .. steps];
    }

    // The roots the engine resolves in a config string inside a for_each body (docs/csharp/sindri-graph.md): {{item}}, {{itemIndex}} (counts from 1) and {{workflow.<field>}}.
    private static List<FieldPickerRowViewModel> LoopRows(bool inLoop) => !inLoop ? [] :
    [
        new(string.Empty, Labels.WfPickerLoopTitle, "item", "item", "any", reference: "item"),
        new(string.Empty, Labels.WfPickerLoopTitle, "itemIndex", "itemIndex", "number", reference: "itemIndex"),
        new(string.Empty, Labels.WfPickerWorkflowTitle, "workflow", "id", "string"),
        new(string.Empty, Labels.WfPickerWorkflowTitle, "workflow", "name", "string"),
        new(string.Empty, Labels.WfPickerWorkflowTitle, "workflow", "runId", "string"),
        new(string.Empty, Labels.WfPickerWorkflowTitle, "workflow", "revision", "number"),
    ];
}
