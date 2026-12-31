using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>One project (projects page spec §6.2): its card (open, finished or hidden) with every link, and its version for a write.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Viewer">Who Linear says the owner is, or null.</param>
/// <param name="Freshness">The freshness line's parts.</param>
/// <param name="Project">The card.</param>
/// <param name="Hidden">Whether it sits in the Hidden fold.</param>
/// <param name="Updates">Its Linear project updates, newest first (issue 5041); empty for a hand-made or hidden project, or when the index holds none.</param>
public sealed record GetProjectResponse(
    AsOf AsOf,
    string? Viewer,
    IReadOnlyList<ProjectFreshnessRow> Freshness,
    ProjectCard Project,
    bool Hidden,
    IReadOnlyList<ProjectUpdate> Updates);
