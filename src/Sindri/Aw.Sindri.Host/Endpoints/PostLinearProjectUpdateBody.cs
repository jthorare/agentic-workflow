using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/linear/projects/{project}/updates; the project comes from the route.</summary>
/// <param name="ClientId">The caller's uuid; a retry sends the same one.</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The update as markdown.</param>
internal sealed record PostLinearProjectUpdateBody(string ClientId, string Health, string Body)
{
    /// <summary>The request for <paramref name="project"/>.</summary>
    /// <param name="project">The route's project id.</param>
    /// <returns>The request.</returns>
    internal PostLinearProjectUpdateRequest ToRequest(string project) => new(project, ClientId, Health, Body);
}
