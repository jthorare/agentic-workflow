using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launch;

/// <summary>
/// One launch for <see cref="ILauncher"/> (API P10a; the shape engine P8 calls with, agreed 2026-10-16). The id is the engine's
/// 'LCH-…' <see cref="LaunchId"/>, not the collector's looser one of this namespace.
/// </summary>
/// <param name="Launch">The launch id; a second call with the same id returns the first call's session.</param>
/// <param name="Item">The item the session works on.</param>
/// <param name="Agent">The catalog entry to run.</param>
/// <param name="Mode">Open, attach or resume (the engine always passes Open).</param>
/// <param name="Attended">True when a person opened it (the viewer shows it); false for the engine's agent runtime (no viewer, tmux, approved argv only).</param>
/// <param name="RepoPath">The repo checkout the session starts in.</param>
/// <param name="Instance">The workflow instance an unattended launch belongs to, or null.</param>
/// <param name="Worktree">The engine-computed worktree '&lt;repo&gt;/.claude/worktrees/sindri-&lt;instance&gt;-&lt;run&gt;' (created by the launcher when missing), or null.</param>
/// <param name="Step">The Step's arguments; non-null only when <paramref name="Attended"/> is false.</param>
/// <param name="Run">The Step run's token, or null.</param>
/// <param name="Resume">For a Resume: the session id to resume (the item's newest resumable launch), else null.</param>
/// <param name="Evaluator">Non-null for the holdout evaluator (LN-LCH2): the launcher runs it in its own scratch checkout instead of <paramref name="Worktree"/>.</param>
public sealed record LaunchRequest(
    LaunchId Launch,
    ItemId Item,
    AgentId Agent,
    LaunchMode Mode,
    bool Attended,
    string RepoPath,
    InstanceAddress? Instance,
    string? Worktree,
    StepArgs? Step,
    RunToken? Run,
    SessionId? Resume = null,
    EvaluatorLaunch? Evaluator = null)
{
    /// <summary>
    /// The commit the run's worktree started from (sandbox spec §3.8): the host-side prepare reads the lockfiles at it, never from the worktree. The engine sets it for a phase workspace (the phase seed);
    /// for any other Step the launcher records the repo's HEAD at the run's first launch and passes the same commit on every re-launch. Null when none is known, and the prepare is then skipped.
    /// </summary>
    public string? BaseCommit { get; init; }

    /// <summary>Null for an attended open and for every recipe Step; the node run an unattended graph launch belongs to (PR 7). Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRunAddress? Node { get; init; }

    /// <summary>The original task's floor when a timer replaces the brief with its reminder.</summary>
    public ModelTier OriginalFloor { get; init; }

    /// <summary>
    /// True when a person picked the step's model for a running step: a risk floor, a cap or a pin then replaces it, where a model the
    /// workflow names is refused.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ModelPreferred { get; init; }

    /// <summary>The earlier node run whose branch and worktree this launch continues, or null for a launch on its own node's branch.</summary>
    public NodeRunAddress? Continues { get; init; }

    /// <summary>With <see cref="Continues"/>, every session the continued step had. The launcher asks about each again right before it starts the new agent.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LaunchId>? EarlierSessions { get; init; }

    /// <summary>Null, or what a person's new session is told first, after the item seed. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Opening { get; init; }

    /// <summary>The card as data for a session whose whole first message is <see cref="Opening"/> (a column's skill line), or null. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CardFile { get; init; }

    /// <summary>With <see cref="CardFile"/>: the instructions of the card's agent, for its system prompt. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Instructions { get; init; }

    /// <summary>The brief of the card's column, which the prompt hook adds to the first message, or null. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ColumnBrief { get; init; }

    /// <summary>True when an attended launch on tmux opens no viewer window, because the card that asked for it shows the terminal. Another host still opens its viewer. Everything else an attended launch gets, it still gets. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NoViewer { get; init; }

    /// <summary>True when a person brings a workflow step's agent back: the step's own launch, except that the person sits at it. It gets no first line, it never waits for memory, and its folder is recorded. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ByPerson { get; init; }

    /// <summary>True when a step's time limit still holds for a session brought back <see cref="ByPerson"/>: it came back to take a message, not because someone asked for it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool KeepsStepTime { get; init; }

    /// <summary>Null, or what a graph node's session is asked to do (PR 7). Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public AgentTask? Task { get; init; }

    /// <summary>Null, or the skill block this Step runs (skill flows spec §3.3): its seed is the skill's invocation alone, and its session gets AW_RESULT, AW_RESULT_SKILL, AW_RESULT_FILE and AW_DIR. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Skills.SkillLaunch? Skill { get; init; }

    /// <summary>Null, or the state's timeout, which the sandbox plan uses as the Step's wall limit instead of the 4 h default (skill flows spec D8). Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan? StepTimeout { get; init; }

    /// <summary>True when the owner's approval for this repo covers the Step's <see cref="StepPolicy.Github"/> ask (skill flows spec D7). Nothing sets it yet. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool GithubPushApproved { get; init; }

    /// <summary>The model an attended launch asks for (issue 5696), or null. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Model { get; init; }

    /// <summary>The effort an attended launch asks for (issue 5696), or null. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Effort { get; init; }

    /// <summary>Null, or the resolved non-protected head branch name of a PR-scoped skill Step (e.g. 'pr-champion', 'address-review'): allowed in the sandbox pre-push hook and exposed as <see cref="PrReference.HeadBranchVariable"/>. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PrHeadBranch { get; init; }

    /// <summary>Called with true just before the launcher makes the launch's worktree and with false once that is over, also when it failed; null when nobody times it. Not called for a folder that is there already. Never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Action<bool>? MakingWorktree { get; init; }
}
