using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Resources;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>Everything the pure plan builder needs for one launch (sandbox spec SB12).</summary>
/// <param name="Launch">The launch.</param>
/// <param name="Item">The item.</param>
/// <param name="Target">The agent.</param>
/// <param name="Repo">The repo name (key of 'sandbox.repos').</param>
/// <param name="Instance">The workflow instance, or null for an attended session.</param>
/// <param name="Paths">The launch's paths.</param>
/// <param name="RunNamespace">The run's ref namespace: 'sindri/&lt;instance&gt;/&lt;run&gt;' (SB5), or 'wf/&lt;workflow&gt;/&lt;short run&gt;' for a graph node.</param>
/// <param name="Policy">The engine's Step policy; null for an attended session, which gets the fixed attended policy (§3.9).</param>
/// <param name="Attended">True for a session the owner opened with 'sindri open'.</param>
/// <param name="StepTimeout">The Step's timeout, or null.</param>
/// <param name="LongMax">'workflow.steps.longMax', or null.</param>
/// <param name="SlotHeld">True when the Step already holds a heavy slot (LN-WF3).</param>
/// <param name="Net">The network facts.</param>
/// <param name="Host">The host facts.</param>
/// <param name="Settings">The approved profile's sandbox section; null means the built-in defaults.</param>
/// <param name="Login">The prepared login, or null for a plan built only to check the form.</param>
/// <param name="OmitGroups">Groups the Step removes from itself (a Step only tightens).</param>
/// <param name="ExtraDeny">More denied paths from the line's capability policy (holdout store, other runs' worktrees).</param>
/// <param name="Learn">The repo's learn history and the launch time; null plans with the profile's mode as it is, with no window.</param>
public sealed record SandboxRequest(
    LaunchId Launch,
    ItemId Item,
    AgentId Target,
    RepoName Repo,
    InstanceAddress? Instance,
    SandboxPaths Paths,
    string RunNamespace,
    StepPolicy? Policy,
    bool Attended,
    TimeSpan? StepTimeout,
    TimeSpan? LongMax,
    bool SlotHeld,
    SandboxNetFacts Net,
    SandboxHostFacts Host,
    SandboxSettings? Settings,
    PreparedLogin? Login,
    IReadOnlyList<string>? OmitGroups = null,
    IReadOnlyList<string>? ExtraDeny = null,
    LearnContext? Learn = null)
{
    /// <summary>The dedicated inference listener for a metered sandbox, otherwise null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? InferencePort { get; init; }

    /// <summary>Null, or a skill block's launch environment (AW_RESULT, AW_RESULT_SKILL, AW_RESULT_FILE, AW_DIR; skill flows spec §3.3, D8): the plan sets them and binds AW_DIR and the skill's bugfix state folder read-write. A skill launch is also not capped by longMax.</summary>
    public IReadOnlyDictionary<string, string>? SkillEnvironment { get; init; }

    /// <summary>Null, or a trial skill launch's --skills folder: the plan mounts it read-only, because the session's home is an empty tmpfs.</summary>
    public string? SkillTrialDirectory { get; init; }

    /// <summary>Null for a Step that is not a skill block; else whether the block pushes and the run is not a trial. False leaves the Step without the agent GitHub token (<see cref="GithubCredentialResolver"/>).</summary>
    public bool? SkillPushes { get; init; }

    /// <summary>Null, or the resource folders and files this run may write (PR 14): each becomes a <see cref="PlanMountKind.State"/> mount.</summary>
    public IReadOnlyList<ResourceMount>? ResourceMounts { get; init; }

    /// <summary>Null, or the block's own per-run limits (PR 14): clamped to the profile's 'sandbox.limits' and the box.</summary>
    public ResourceLimitOverride? ResourceLimits { get; init; }

    /// <summary>True when the owner's approval for this repo covers the Step's <see cref="StepPolicy.Github"/> ask (skill flows spec D7). Nothing sets it yet, so an ask stays scrubbed.</summary>
    public bool GithubPushApproved { get; init; }

    /// <summary>True when a person brought a Step's agent back: everything is the Step's, but its wall time is that of a session a person opened.</summary>
    public bool ByPerson { get; init; }

    /// <summary>True when a step's wall time still holds although the session is a person's.</summary>
    public bool KeepsStepTime { get; init; }

    /// <summary>The host groups a graph node adds (<see cref="AgentTask.HostGroups"/>): 'github' for a node that names a repo, and its connections' groups. Null for any other launch.</summary>
    public IReadOnlyList<string>? AddGroups { get; init; }

    /// <summary>Null, or one non-protected branch name (a PR's head branch) the sandbox pre-push hook allows in addition to <see cref="RunNamespace"/> when GitHub push is enabled.</summary>
    public string? AllowedPushBranch { get; init; }

    /// <summary>Null, or the folder of the files a person gave this launch's agent (issue 6083): its card's, else its own. Bound read-only; no other owner's folder is.</summary>
    public string? Attachments { get; init; }

    /// <summary>External HTTP/HTTPS hostnames parsed from the host's registered MCP configs for this agent; allowed through the 'mcp' host group when non-empty.</summary>
    public IReadOnlyList<string>? McpHosts { get; init; }
}
