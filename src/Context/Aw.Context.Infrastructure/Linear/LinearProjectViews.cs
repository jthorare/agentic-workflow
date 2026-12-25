using System.Globalization;
using Aw.Context.Core.Linear;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>Linear's project and status update as Context's own records (issue 4980): what the project writes answer with and the live reads return.</summary>
internal static class LinearProjectViews
{
    /// <summary>The view of a project.</summary>
    /// <param name="project">The project as Linear serves it.</param>
    /// <returns>The view, or null for a project without a usable id.</returns>
    public static LinearProjectView? Of(LinearLiveProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return LinearExternalIds.Of(project.Id) is { } id
            ? new LinearProjectView(
                id, project.Name, string.IsNullOrEmpty(project.Description) ? null : project.Description, project.Url, project.Status?.Type, LinearExternalIds.Of(project.Lead),
                Day(project.StartDate), Day(project.TargetDate), [.. (project.Teams?.Nodes ?? []).Select(static t => t.Key).Order(StringComparer.Ordinal)], project.UpdatedAt)
            : null;
    }

    /// <summary>The row of a status update.</summary>
    /// <param name="update">The update as Linear serves it.</param>
    /// <returns>The row, or null for an update without a usable id, project, author or health (defensive check: skipped with no log or count; Linear's schema sends all four).</returns>
    public static LinearProjectUpdateRow? Row(LinearProjectUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return LinearExternalIds.Of(update.Id) is { } id && LinearExternalIds.Of(update.Project) is { } project && LinearExternalIds.Of(update.User) is { } author && update.Health is { Length: > 0 } health
            ? new LinearProjectUpdateRow(id, project, health, update.Body, author, update.CreatedAt)
            : null;
    }

    private static DateOnly? Day(string? day) =>
        DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
}
