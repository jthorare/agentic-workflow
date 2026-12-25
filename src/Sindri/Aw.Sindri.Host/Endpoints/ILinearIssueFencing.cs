using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.LinearConnection;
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

    /// <summary>A session's edit as it goes on: its opened values out of the fence (it read them fenced, <see cref="One"/>, and the conflict check compares them with Linear's plain text), and a new value that holds the fence refused.</summary>
    /// <param name="body">The edit as the session sent it.</param>
    /// <returns>The edit (an opened value that isn't one whole fence stays as sent), or SND-CLI-003 for a new title or description with the fence in it.</returns>
    public Result<ChangeLinearIssueBody> Sent(ChangeLinearIssueBody body);

    /// <summary>The triage queue as a session reads it (#5249).</summary>
    /// <param name="triage">The triage queue.</param>
    /// <returns>The JSON answer with titles and Linear names fenced.</returns>
    public IResult Triage(GetLinearTriageResponse triage);

    /// <summary>A team's pickers as a session reads them.</summary>
    /// <param name="lookups">The pickers.</param>
    /// <returns>The JSON answer with the names of the team, states, members, labels and cycles fenced.</returns>
    public IResult Lookups(LinearLookupsResponse lookups);

    /// <summary>The Linear connection as a session reads it.</summary>
    /// <param name="connection">The connection.</param>
    /// <returns>The JSON answer with the team names fenced.</returns>
    public IResult Connection(LinearConnectionView connection);

    /// <summary>The changes since a marker as a session reads them.</summary>
    /// <param name="since">The changes.</param>
    /// <returns>The JSON answer with titles and the names of people and states fenced.</returns>
    public IResult Since(LinearSinceResponse since);

    /// <summary>An applied edit as a session reads it.</summary>
    /// <param name="change">The edit, with the re-read issue.</param>
    /// <returns>The JSON answer with the issue fenced as <see cref="One"/> fences it.</returns>
    public IResult Changed(LinearChangeApplied change);

    /// <summary>The Linear parts of a conflict as a session reads them.</summary>
    /// <param name="conflict">The conflict: the differing fields and Linear's issue.</param>
    /// <returns>The two members of the 409: each field with a title's or a description's values fenced (an id is no text and stays plain), and the issue fenced as <see cref="One"/> fences it.</returns>
    public (JsonElement Fields, JsonElement Issue) Conflict(LinearChangeConflict conflict);

    /// <summary>A posted comment as a session reads it.</summary>
    /// <param name="comment">The comment's answer.</param>
    /// <returns>The JSON answer with the comment's text and its author's name fenced.</returns>
    public IResult Commented(CommentLinearIssueResponse comment);

    /// <summary>A created issue as a session reads it.</summary>
    /// <param name="created">The create's answer.</param>
    /// <param name="location">The 201 Location header URI.</param>
    /// <returns>The 201's JSON body with the title and the names fenced.</returns>
    public IResult Created(CreateLinearIssueResponse created, string location);

    /// <summary>A live project as a caller that asked for the fence reads it (#5489; a session's has no text to fence).</summary>
    /// <param name="project">The project.</param>
    /// <returns>The JSON answer with the name and description fenced.</returns>
    public IResult Project(LinearProjectWriteView project);

    /// <summary>Refuses a session's new project whose name or description holds the fence of an issue read or of a project read.</summary>
    /// <param name="name">The name as the session sent it.</param>
    /// <param name="description">The description as the session sent it, or null.</param>
    /// <returns>SND-CLI-003, or null when neither holds a fence.</returns>
    public Error? NewProject(string? name, string? description);

    /// <summary>A session's project update as it goes on: a body that holds the fence of an issue read or of a project read is refused.</summary>
    /// <param name="body">The update as the session sent it.</param>
    /// <returns>The update unchanged, or SND-CLI-003.</returns>
    public Result<PostLinearProjectUpdateBody> Sent(PostLinearProjectUpdateBody body);

    /// <summary>A posted project update as a session reads it.</summary>
    /// <param name="update">The update's answer.</param>
    /// <returns>The JSON answer with the update's text fenced.</returns>
    public IResult Updated(PostLinearProjectUpdateResponse update);

    /// <summary>A session's project edit as it goes on: a new name or description that holds the fence of an issue read or of a project read is refused. Its opened values are hashes, so nothing is taken out of a fence.</summary>
    /// <param name="body">The edit as the session sent it.</param>
    /// <returns>The edit unchanged, or SND-CLI-003.</returns>
    public Result<ChangeLinearProjectBody> Sent(ChangeLinearProjectBody body);

    /// <summary>The members of a project edit's 409 as a session reads them.</summary>
    /// <param name="conflict">The conflict.</param>
    /// <returns>The differing fields with a name's and a description's Linear value fenced (the opened one is a hash), and the project with the name and description it has fenced.</returns>
    public (JsonElement Fields, JsonElement Project) Conflict(LinearProjectChangeConflict conflict);

    /// <summary>A live Linear project milestone as a session reads it (issue 6110).</summary>
    public IResult Milestone(LinearMilestoneResponse milestone);
}
