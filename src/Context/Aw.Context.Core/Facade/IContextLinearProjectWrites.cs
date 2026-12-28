using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Facade;

/// <summary>
/// The Linear project writes (boards spec D5, issue 4980): create a project, edit one, post a status update on one. Kept beside <see cref="IContextLinearWrites"/> because a project write answers with a project or a status update, never an issue.
/// Every method is the owner's: an agent session is refused (SND-CONTEXT-020) before anything is read or sent. The local checks (a name of 1 to 255 characters, a description or update text of up to 65,536, a known health, at least one team,
/// a change that sets a field) are refused as SND-LINEAR-015 before anything is sent. A refusal comes back as a Result error with its SND-LINEAR code (002 no write key, 004 key refused, 005 no such project in the profile's teams,
/// 010 unreachable, 012 rate limited, 015 Linear said no); a write that was sent comes back as a <see cref="LinearProjectWriteOutcome"/>, and an unknown outcome is a value, not an error.
/// </summary>
public interface IContextLinearProjectWrites
{
    /// <summary>Reads one project live from Linear, so a caller can check its teams, its lead or the values a form opened with before it writes.</summary>
    /// <param name="projectId">The project's Linear id, or the id at the end of its url.</param>
    /// <param name="scope">The profile's settings and repos, and the caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The project as Linear has it now; SND-LINEAR-005 when Linear has none in the profile's teams, 010 when Linear can't be reached; SND-CONTEXT-020 for a session.</returns>
    public ValueTask<Result<LinearProjectView>> LiveProject(ExternalId projectId, ContextScope scope, CancellationToken cancellationToken);

    /// <summary>Lists one team's projects live from Linear (issue 6102). The names and the leads' names are cleaned as the projects feed would store them.</summary>
    /// <param name="team">The team's key.</param>
    /// <param name="scope">The profile's settings and repos, and the caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The projects; SND-LINEAR-005 when the profile doesn't name the team, 010 when Linear can't be reached; SND-CONTEXT-001 for a bad scrub pattern; SND-CONTEXT-020 for a session.</returns>
    public ValueTask<Result<LinearTeamProjects>> TeamProjects(string team, ContextScope scope, CancellationToken cancellationToken);

    /// <summary>The project with its name and description as the projects feed would store them: through the ingest clean (a link keeps only its text; images, HTML comments, invisible characters and secrets go) and cut to the stored length. Lets a caller compare a stored value with Linear's live one. Reads and sends nothing.</summary>
    /// <param name="live">The project as Linear has it.</param>
    /// <param name="scope">The profile's settings (its extra scrub patterns) and repos, and the caller.</param>
    /// <returns>The project, everything but the name and the description unchanged; SND-CONTEXT-001 for a bad scrub pattern; SND-CONTEXT-020 for a session.</returns>
    public Result<LinearProjectView> AsStored(LinearProjectView live, ContextScope scope);

    /// <summary>Creates a project. When Linear gives no answer, the one re-read looks for the project by <paramref name="clientId"/>.</summary>
    /// <param name="draft">The project.</param>
    /// <param name="clientId">The id the project is created with; a retry sends the same one, so it is never created twice.</param>
    /// <param name="scope">The profile's settings and repos, and the caller.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns><see cref="LinearProjectWriteApplied"/> or <see cref="LinearProjectWriteUnknown"/>; SND-LINEAR-015, 002, 004, 010, 012; SND-CONTEXT-020 for a session.</returns>
    public ValueTask<Result<LinearProjectWriteOutcome>> CreateProject(LinearProjectDraft draft, LinearClientId clientId, ContextScope scope, CancellationToken cancellationToken);

    /// <summary>Changes the fields that are set. The project is read live first (SND-LINEAR-005 when Linear has none in the profile's teams), and a change that would replace a value set since <see cref="LinearProjectChange.Seen"/> is not sent. Takes no client id: when Linear gives no answer, the one re-read compares the sent fields' values.</summary>
    /// <param name="projectId">The project's Linear id.</param>
    /// <param name="change">The fields to send.</param>
    /// <param name="scope">The profile's settings and repos, and the caller.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns><see cref="LinearProjectWriteApplied"/>, <see cref="LinearProjectWriteUnknown"/> or <see cref="LinearProjectWriteConflict"/> (nothing sent); SND-LINEAR-005, 015, 002, 004, 010, 012; SND-CONTEXT-020 for a session.</returns>
    public ValueTask<Result<LinearProjectWriteOutcome>> ChangeProject(ExternalId projectId, LinearProjectChange change, ContextScope scope, CancellationToken cancellationToken);

    /// <summary>Posts a status update on a project and keeps the row Linear answered with in the store, so a read shows it before the feed's next tick. The project is read live first (SND-LINEAR-005). When Linear gives no answer, the one re-read looks for the update by the draft's client id.</summary>
    /// <param name="projectId">The project's Linear id.</param>
    /// <param name="update">The health, the text and the client id; a retry sends the same client id, so it is never posted twice.</param>
    /// <param name="scope">The profile's settings and repos, and the caller.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns><see cref="LinearProjectUpdatePosted"/> or <see cref="LinearProjectWriteUnknown"/>; SND-LINEAR-005, 015, 002, 004, 010, 012; SND-CONTEXT-020 for a session.</returns>
    public ValueTask<Result<LinearProjectWriteOutcome>> PostProjectUpdate(ExternalId projectId, LinearProjectUpdateDraft update, ContextScope scope, CancellationToken cancellationToken);
}
