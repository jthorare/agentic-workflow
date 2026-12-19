using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>'GET /sindri/linear/projects/{project}' (#5489; query): one project as Linear has it now, read live. The owner's only: its name and description are Linear's own text, not the cleaned copy Sindri stores.</summary>
/// <param name="Project">The project's Linear id, or the id at the end of its url.</param>
internal sealed record GetLiveLinearProjectRequest(string Project) : IQuery<LinearProjectWriteView>;
