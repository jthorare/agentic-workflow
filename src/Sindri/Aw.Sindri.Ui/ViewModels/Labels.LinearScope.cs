using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Work &gt; Linear scope picker, group headings and match reasons (#5258).</summary>
internal static partial class Labels
{
    /// <summary>The scope picker's accessible name.</summary>
    internal const string LinearScopeLabel = "Scope";

    /// <summary>The default scope: assigned to you or in projects you lead.</summary>
    internal const string LinearScopeMyWork = "My work";

    /// <summary>The assigned-only scope.</summary>
    internal const string LinearScopeAssigned = "Assigned to me";

    /// <summary>The led-projects scope.</summary>
    internal const string LinearScopeProjects = "Projects I lead";

    /// <summary>The state choice that includes completed and canceled issues.</summary>
    internal const string LinearStateAll = "All states";

    /// <summary>The empty line for My work when no filter is on.</summary>
    internal const string LinearNoneMyWork = "No open issues assigned to you or in projects you lead";

    /// <summary>The empty line for Projects I lead when no filter is on.</summary>
    internal const string LinearNoneProjects = "No open issues in projects you lead";

    /// <summary>The first group's heading for the active scope.</summary>
    /// <param name="scope">The scope value (<see cref="UiPreferences.ScopeMyWork"/>, <see cref="UiPreferences.ScopeAssigned"/> or <see cref="UiPreferences.ScopeProjects"/>).</param>
    /// <returns>The heading.</returns>
    internal static string LinearScopeHeading(string scope) =>
        string.Equals(scope, UiPreferences.ScopeAssigned, StringComparison.Ordinal) ? LinearScopeAssigned
        : string.Equals(scope, UiPreferences.ScopeProjects, StringComparison.Ordinal) ? LinearScopeProjects
        : LinearScopeMyWork;

    /// <summary>The first group's empty line for the active scope when no filter is on.</summary>
    /// <param name="scope">The scope value.</param>
    /// <returns>The empty line.</returns>
    internal static string LinearScopeEmpty(string scope) =>
        string.Equals(scope, UiPreferences.ScopeAssigned, StringComparison.Ordinal) ? LinearNoneAssigned
        : string.Equals(scope, UiPreferences.ScopeProjects, StringComparison.Ordinal) ? LinearNoneProjects
        : LinearNoneMyWork;

    /// <summary>Why a row matched the active scope, naming its project when it matched through a led project; empty when the server sent no reason.</summary>
    /// <param name="row">The issue row.</param>
    /// <returns>The plain-text reason, or empty.</returns>
    internal static string LinearMatchReason(LinearIssueRow row)
    {
        if (row.MatchedBy is not { Count: > 0 } reasons)
        {
            return string.Empty;
        }

        var assigned = reasons.Contains("assigned", StringComparer.Ordinal);
        var project = reasons.Contains("project", StringComparer.Ordinal);
        var projectPart = row.Project is { } p ? "Project: " + UntrustedText.Line(p.Name) : LinearScopeProjects;
        return assigned && project ? "Assigned · " + projectPart
            : project ? projectPart
            : assigned ? LinearScopeAssigned
            : string.Empty;
    }
}
