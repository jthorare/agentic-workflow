namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's health rules list (<see cref="ProjectSheetViewModel"/>, continued; issue 3168). Stub: the fix draws it.</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>The "How health is worked out" heading.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string HealthRulesHeading => Labels.ProjectHealthRulesHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>The fixed rules behind the derived health, the matched one marked; empty until the server serves them.</summary>
    public IReadOnlyList<ProjectHealthRuleRow> HealthRules { get; private set => Set(ref field, value); } = [];
}
