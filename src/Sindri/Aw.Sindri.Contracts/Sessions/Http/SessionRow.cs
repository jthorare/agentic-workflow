using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>
/// One live session as a client sees it (collector spec CA-1). Never in a row: the transcript path, the cwd, the environment, the messaging socket, the bridge session id
/// or the socket path. <c>Title</c> and <c>Pid</c> are for human callers only.
/// </summary>
/// <param name="Ref">'&lt;provider&gt;/&lt;id&gt;'.</param>
/// <param name="Provider">The agent.</param>
/// <param name="ProviderLabel">What a person calls it ('Claude Code').</param>
/// <param name="Id">The session id.</param>
/// <param name="IdKnown">False for a 'pid-…' id.</param>
/// <param name="State">What it is doing.</param>
/// <param name="Asking">Why it waits, when it is asking.</param>
/// <param name="StateSource">Where the state came from.</param>
/// <param name="Estimated">True when the state is a guess from the transcript's age.</param>
/// <param name="Repo">The profile repo it works in.</param>
/// <param name="Worktree">Its path from the repo's checkout; null in the checkout itself.</param>
/// <param name="Host">What shows it.</param>
/// <param name="Lane">Its Meta lane.</param>
/// <param name="LaunchId">The Sindri launch it belongs to.</param>
/// <param name="StartedAt">When the session started.</param>
/// <param name="Since">When the current state began.</param>
/// <param name="Focus">Whether Focus can run.</param>
public sealed record SessionRow(
    string Ref, AgentId Provider, string ProviderLabel, SessionId Id, bool IdKnown, SessionState State, SessionAsking? Asking, StateSource StateSource, bool Estimated,
    RepoName? Repo, string? Worktree, SessionHostRow Host, SessionLane? Lane, LaunchId? LaunchId, DateTimeOffset? StartedAt, DateTimeOffset Since, SessionFocus Focus)
{
    public string? Title { get; init; }
    public LaunchStep? Launch { get; init; }
    public int? Pid { get; init; }
    public Aw.Sindri.Contracts.Sessions.Http.SessionSandbox? Sandbox { get; init; }
    public DateTimeOffset? BackgroundSince { get; init; }

    /// <summary>True for an agent working on a board card outside a workflow.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool BoardAgent { get; init; }
}
