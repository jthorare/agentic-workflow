using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>'GET /sindri/linear/projects/{project}' (#5489; query): one project as Linear has it now, read live. A person gets Linear's own name and description, not the cleaned copy Sindri stores; an agent session gets a SHA-256 of each and no text.</summary>
/// <param name="Project">The project's Linear id, or the id at the end of its url.</param>
internal sealed record GetLiveLinearProjectRequest(string Project) : IQuery<LinearProjectWriteView>;
