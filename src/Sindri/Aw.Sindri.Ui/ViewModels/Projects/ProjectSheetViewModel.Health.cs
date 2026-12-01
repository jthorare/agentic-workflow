using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's health rules list (<see cref="ProjectSheetViewModel"/>, continued; issue 3168): the rules as the server serves them, the one that gave the project's level marked.</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>The "How health is worked out" heading.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string HealthRulesHeading => Labels.ProjectHealthRulesHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>The fixed rules behind the derived health, the matched one marked; empty until the server serves them.</summary>
    public IReadOnlyList<ProjectHealthRuleRow> HealthRules { get; private set => Set(ref field, value); } = [];

    // the definition line has no level and never matches; with no health nothing matches
    private static ProjectHealthRuleRow[] RuleRows(IReadOnlyList<ProjectHealthRuleView>? rules, string? level) =>
        [.. (rules ?? []).Select(r => new ProjectHealthRuleRow(r.Text, level is not null && string.Equals(r.Level, level, StringComparison.Ordinal)))];
}
