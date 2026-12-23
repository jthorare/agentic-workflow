using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Post a status update on a Linear project (POST /sindri/linear/projects/{project}/updates; boards spec D5, #4980): desk class, a person or an agent session.</summary>
/// <param name="Project">The project's Linear id, or the id at the end of its url.</param>
/// <param name="ClientId">The caller's uuid; a retry sends the same one, so the update is never posted twice.</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The update as markdown, 1 to 65,536 characters.</param>
internal sealed record PostLinearProjectUpdateRequest(string Project, string ClientId, string Health, string Body) : ICommand<PostLinearProjectUpdateResponse>;
