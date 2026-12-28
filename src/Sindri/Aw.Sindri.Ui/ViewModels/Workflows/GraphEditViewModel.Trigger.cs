namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The graph edits (<see cref="GraphEditViewModel"/>, continued): the one trigger of a workflow (#3075).</summary>
internal sealed partial class GraphEditViewModel
{
    /// <summary>True while the block picker is open on a workflow that has a trigger.</summary>
    public bool HasReplaceTrigger => _mode == Mode.Add && TriggerId() is not null;

#pragma warning disable CA1822, MA0041 // fixed words are a property because the view binds them
    /// <summary>The picker's line saying that a trigger replaces the old one.</summary>
    public string ReplaceTriggerText => Labels.WfEditReplaceTrigger;
#pragma warning restore CA1822, MA0041

    private string? TriggerId()
    {
        var kinds = Editor.Groups.SelectMany(static g => g.Blocks).Where(static b => b.IsTrigger).Select(static b => b.Type).ToHashSet(StringComparer.Ordinal);
        return Editor.Nodes.FirstOrDefault(n => kinds.Contains(n.Type))?.Id;
    }
}
