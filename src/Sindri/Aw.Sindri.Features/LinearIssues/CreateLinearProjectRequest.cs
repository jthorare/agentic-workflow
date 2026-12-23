using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Create a Linear project (POST /sindri/linear/projects; boards spec D5, #4980): desk class, a person or an agent session. The teams and the lead are checked against the stored lookups before anything is sent.</summary>
/// <param name="ClientId">The caller's uuid; a retry sends the same one, so the project is never created twice.</param>
/// <param name="Name">The name, 1 to 255 characters.</param>
/// <param name="Teams">The keys of the project's teams, 'ENG'; at least one, each one the profile picked (SND-LINEAR-003).</param>
/// <param name="Description">The short summary, or null.</param>
/// <param name="Lead">The lead: an active member of one of the teams, by Linear id or whole name (SND-LINEAR-006), or null for none.</param>
/// <param name="StartDate">The planned start, or null.</param>
/// <param name="TargetDate">The planned end, or null.</param>
internal sealed record CreateLinearProjectRequest(
    string ClientId,
    string Name,
    IReadOnlyList<string>? Teams = null,
    string? Description = null,
    string? Lead = null,
    DateOnly? StartDate = null,
    DateOnly? TargetDate = null) : ICommand<CreateLinearProjectResponse>;
