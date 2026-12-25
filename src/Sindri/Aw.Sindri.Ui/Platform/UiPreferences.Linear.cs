namespace Aw.Sindri.Ui.Platform;

/// <summary>The Work &gt; Linear scope preference (<see cref="UiPreferences"/>, continued; #5258).</summary>
internal sealed partial record UiPreferences
{
    /// <summary>My work: issues assigned to me or in projects I lead (the default).</summary>
    internal const string ScopeMyWork = "my-work";

    /// <summary>Assigned to me only.</summary>
    internal const string ScopeAssigned = "assigned";

    /// <summary>Projects I lead only.</summary>
    internal const string ScopeProjects = "projects";

    private bool SameLinear(UiPreferences other) =>
        string.Equals(LinearSince, other.LinearSince, StringComparison.Ordinal)
        && LinearUpdatesCollapsed == other.LinearUpdatesCollapsed
        && string.Equals(LinearScope, other.LinearScope, StringComparison.Ordinal);

    private static string ClampLinearScope(string? scope) =>
        string.Equals(scope, ScopeAssigned, StringComparison.Ordinal) ? ScopeAssigned
        : string.Equals(scope, ScopeProjects, StringComparison.Ordinal) ? ScopeProjects
        : ScopeMyWork;
}
