using Aw.Context.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>A project as Linear answered a write (#4980) or the owner's live read (#5489). The name and description are Linear's own text, which the ingest clean never saw; the routes that answer with one are the owner's only, so no session gets it and it is never fenced.</summary>
/// <param name="Project">The project's key, 'linear:project/&lt;id&gt;', as the project verbs take it.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The short summary; empty when it has none.</param>
/// <param name="Url">The project's page in Linear, or null when Linear sent none.</param>
/// <param name="State">Linear's status type ('backlog', 'planned', 'started', 'paused', 'completed', 'canceled'), or null when Linear sent none.</param>
/// <param name="LeadId">The lead's Linear user id, or null for none.</param>
/// <param name="StartDate">The planned start, or null.</param>
/// <param name="TargetDate">The planned end, or null.</param>
/// <param name="Teams">The keys of the project's teams.</param>
/// <param name="UpdatedAt">When Linear last changed it.</param>
internal sealed record LinearProjectWriteView(
    string Project,
    string Name,
    string Description,
    string? Url,
    string? State,
    string? LeadId,
    DateOnly? StartDate,
    DateOnly? TargetDate,
    IReadOnlyList<string> Teams,
    DateTimeOffset UpdatedAt)
{
    /// <summary>What a project key starts with.</summary>
    internal const string KeyPrefix = "linear:project/";

    /// <summary>The view of one of Context's projects.</summary>
    /// <param name="project">The project as Linear has it.</param>
    /// <returns>The view.</returns>
    internal static LinearProjectWriteView Of(LinearProjectView project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new LinearProjectWriteView(
            KeyPrefix + project.Id.Value, project.Name, project.Description ?? string.Empty, project.Url, project.State, project.LeadId?.Value, project.StartDate, project.TargetDate, project.TeamKeys, project.UpdatedAt);
    }
}
