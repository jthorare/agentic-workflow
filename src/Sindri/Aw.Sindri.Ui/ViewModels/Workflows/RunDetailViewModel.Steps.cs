namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The run page's view model (<see cref="RunDetailViewModel"/>, continued): which step cards show and which fold away.</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The cards that show.</summary>
    public IReadOnlyList<NodeGroupViewModel> ShownGroups => Groups;

    /// <summary>The cards of the skipped steps.</summary>
    public IReadOnlyList<NodeGroupViewModel> SkippedGroups { get; } = [];

    /// <summary>True when a step was skipped.</summary>
    public bool HasSkipped => SkippedGroups.Count > 0;

    /// <summary>"4 steps skipped".</summary>
    public string SkippedText { get; } = string.Empty;
}
