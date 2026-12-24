using Aw.Context.Core.Linear;

namespace Aw.Context.Features.WriteLinear;

/// <summary>Whether a project as Linear has it now holds a change: every field the change sent is at the value it sent (the one re-read after an edit got no answer, issue 4980).</summary>
internal static class LinearProjectChangeApplied
{
    /// <summary>Compares the sent fields with the project.</summary>
    /// <param name="change">The change that was sent.</param>
    /// <param name="project">The project as the re-read saw it.</param>
    /// <returns>True when every field the change set holds the value it set.</returns>
    public static bool In(LinearProjectChange change, LinearProjectView project)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(project);
        return Holds(change.Name, project.Name)
            && Text(change.Description, project.Description)
            && Holds(change.LeadId, project.LeadId)
            && Holds(change.StartDate, project.StartDate)
            && Holds(change.TargetDate, project.TargetDate);
    }

    private static bool Holds<T>(LinearFieldChange<T> field, T current) => !field.IsSet || EqualityComparer<T>.Default.Equals(field.Value, current);

    // why: Linear answers a cleared description as ""
    private static bool Text(LinearFieldChange<string?> field, string? current) => !field.IsSet || string.Equals(field.Value ?? "", current ?? "", StringComparison.Ordinal);
}
