using System.Text.Json;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Writes the Linear issue list for a session caller with the Linear-typed text inside the untrusted fence (Linear hub spec §3). A port for the same reason as <see cref="IProjectFencing"/>:
/// the fence lives in the MCP namespace, which already depends on this one (ARCH-CYCLE-001).
/// </summary>
internal interface ILinearIssueFencing
{
    /// <summary>The list as a session reads it.</summary>
    /// <param name="list">The list.</param>
    /// <returns>The JSON answer with titles and the names of states, people, projects, cycles and labels fenced.</returns>
    public IResult List(ListLinearIssuesResponse list);

    /// <summary>One issue as a session reads it.</summary>
    /// <param name="issue">The issue.</param>
    /// <returns>The JSON answer with the title, description, comments and names fenced.</returns>
    public IResult One(GetLinearIssueResponse issue);

    /// <summary>A session's edit with its opened values out of the fence: it read them fenced (<see cref="One"/>), and the conflict check compares them with Linear's plain text.</summary>
    /// <param name="body">The edit as the session sent it.</param>
    /// <returns>The edit; an opened value that isn't one whole fence, and every new value, stays as sent.</returns>
    public ChangeLinearIssueBody Opened(ChangeLinearIssueBody body);

    /// <summary>The members of an edit's 409 as a session reads them.</summary>
    /// <param name="conflict">The conflict.</param>
    /// <returns>The differing fields with a title's and a description's values fenced, and the issue fenced as <see cref="One"/> fences it.</returns>
    public (JsonElement Fields, JsonElement Issue) Conflict(LinearChangeConflict conflict);
}
