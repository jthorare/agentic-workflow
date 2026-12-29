using Aw.Sindri.Core.Projects.Vocabulary;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>One project of a team. Name and lead came from Linear: untrusted, fenced for a session.</summary>
/// <param name="Key">'linear:project/&lt;id&gt;', as sindri_projects names it.</param>
/// <param name="Name">Linear's name.</param>
/// <param name="State">The state in the Projects page's words, or null when Linear's status is unknown.</param>
/// <param name="Lead">The lead's name, or null.</param>
/// <param name="Url">The project's Linear url when it is one a result may carry, else null.</param>
internal sealed record LinearTeamProjectRow(string Key, string Name, ProjectState? State, string? Lead, string? Url);
