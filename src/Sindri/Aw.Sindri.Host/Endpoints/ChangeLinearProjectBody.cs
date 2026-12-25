using System.Text.Json;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/linear/projects/{project}/change: only the changed fields, under the same names in both. A part left out is empty.</summary>
/// <param name="Opened">The values a form opened with; a field left out is not compared with Linear's.</param>
/// <param name="Set">The new values (null clears the description, the lead and either date).</param>
/// <param name="OpenedSha256">The opened name and description as the hashes a session's live read gave.</param>
internal sealed record ChangeLinearProjectBody(Dictionary<string, JsonElement>? Opened = null, Dictionary<string, JsonElement>? Set = null, Dictionary<string, string>? OpenedSha256 = null)
{
    /// <summary>The request for the project <paramref name="project"/> names.</summary>
    /// <param name="project">The route's project id.</param>
    /// <returns>The request.</returns>
    internal ChangeLinearProjectRequest ToRequest(string project) => new(project, Opened ?? [], Set ?? [], OpenedSha256);
}
