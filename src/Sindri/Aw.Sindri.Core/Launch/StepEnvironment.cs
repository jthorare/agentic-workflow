
namespace Aw.Sindri.Core.Launch;

/// <summary>The run environment an unattended Step's session gets through <see cref="ISessionHost.Start"/> (scoping-station spec W11, L-17(b)).</summary>
public static class StepEnvironment
{
    /// <summary>The variable naming the instance address.</summary>
    public const string Instance = "AW_SINDRI_INSTANCE";

    /// <summary>The variable naming the Step directory the agent reads its facts from and writes its outputs to.</summary>
    public const string RunDirectory = "AW_SINDRI_RUN_DIR";

    /// <summary>
    /// The file 'workflow complete' leaves in the run directory's output folder for a report it did not send because Sindri was stopped (issue 6716): the names of the outputs it kept, one per
    /// line, so it is empty for a report without outputs. No output can have this name.
    /// </summary>
    public const string ReportedMarker = ".reported";

    /// <summary>
    /// The Step's run directory (sandbox spec SB17): $AW_SINDRI_HOME/workflow/runs/&lt;instance&gt;/&lt;state&gt;/&lt;launch&gt;/, one per launch so a relaunch starts empty.
    /// Without a Sindri home (a test launcher) it is the policy's writable path, else the request's worktree. Null for a human open, which has no Step.
    /// </summary>
    /// <param name="request">The launch.</param>
    /// <param name="sindriHome">Sindri's own home (never a session home), or null.</param>
    /// <returns>The absolute path, or null.</returns>
    public static string? RunDirectoryOf(LaunchRequest request, string? sindriHome)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Node is not null ? NodeRunDirectory(request, sindriHome) : StepRunDirectory(request, sindriHome);
    }

    // why: a node run's directory is keyed by its launch, whose id has no ':' or '@'
    private static string? NodeRunDirectory(LaunchRequest request, string? sindriHome) =>
        request.Step is not { } step ? null : sindriHome is not null ? RunDirectoryAtNode(request.Launch, sindriHome) : step.Policy?.WritablePath ?? request.Worktree;

    private static string? StepRunDirectory(LaunchRequest request, string? sindriHome)
    {
        if (request.Step is not { } step || request.Instance is not { } instance)
        {
            return null;
        }

        return sindriHome is not null
            ? RunDirectoryAt(WorkflowInstanceId.Of(instance), step.Ref.State, request.Launch, sindriHome)
            : step.Policy?.WritablePath ?? request.Worktree;
    }

    /// <summary>The branch a launch's PR head is fetched to: set for an unattended skill Step or graph run_skill node with a 'pr' input, null for any other launch. The one condition the fetch and the sandbox environment share.</summary>
    /// <param name="request">The launch.</param>
    /// <returns>The branch, or null.</returns>
    public static string? PrBranchOf(LaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request is not { Attended: false, Skill: { } skill } || !skill.Inputs.ContainsKey(PrReference.InputKey))
        {
            return null;
        }

        return (request.Continues ?? request.Node) is { } node ? PrReference.BranchOf(node)
            : request is { Instance: { } instance, Run: { } run } ? PrReference.BranchOf(WorkflowInstanceId.Of(instance), run.Number)
            : null;
    }

    /// <summary>A graph node run's run directory (PR 7): $AW_SINDRI_HOME/workflow/nodes/&lt;launch&gt;/, one per launch so a relaunch starts empty.</summary>
    /// <param name="launch">The node run's launch.</param>
    /// <param name="sindriHome">Sindri's own home.</param>
    /// <returns>The absolute path.</returns>
    public static string RunDirectoryAtNode(LaunchId launch, string sindriHome)
        => $"{sindriHome.TrimEnd('/')}/workflow/nodes/{launch.Value}";

    /// <summary>The same directory from its parts, for the caller that has no request yet (a skill launch's seed names it).</summary>
    /// <param name="workflow">The instance.</param>
    /// <param name="state">The Step's state name.</param>
    /// <param name="launch">The launch.</param>
    /// <param name="sindriHome">Sindri's own home.</param>
    /// <returns>The absolute path.</returns>
    public static string RunDirectoryAt(WorkflowInstanceId workflow, string state, LaunchId launch, string sindriHome)
        => $"{sindriHome.TrimEnd('/')}/workflow/runs/{workflow.Value}/{state}/{launch.Value}";

    /// <summary>The variables for <paramref name="request"/>: the instance for an unattended Step, and its run directory when it has one (<see cref="RunDirectoryOf"/>), none for a human open.</summary>
    /// <param name="request">The launch.</param>
    /// <param name="sindriHome">Sindri's own home, or null.</param>
    /// <returns>Name to value.</returns>
    public static IReadOnlyDictionary<string, string> For(LaunchRequest request, string? sindriHome)
    {
        ArgumentNullException.ThrowIfNull(request);
        Dictionary<string, string> env = new(StringComparer.Ordinal);
        if (request is { Step: not null, Node: not null } && RunDirectoryOf(request, sindriHome) is { } nodeDirectory)
        {
            env[RunDirectory] = nodeDirectory;
            if (request.Skill is { } nodeSkill)
            {
                foreach (var (name, value) in SkillLaunchEnv.ResultOnly(nodeSkill.Skill, request.Launch, nodeDirectory))
                {
                    env[name] = value;
                }
            }
        }

        if (request.Step is not null && request.Instance is { } instance)
        {
            env[Instance] = instance.Value;
            if (RunDirectoryOf(request, sindriHome) is { } directory)
            {
                env[RunDirectory] = directory;
                if (request.Skill is { } skill)
                {
                    foreach (var (name, value) in SkillLaunchEnv.ResultOnly(skill.Skill, request.Launch, directory))
                    {
                        env[name] = value;   // why: the repo slug (AW_DIR) is the sandbox step's to compute; a launch with no plan gets the result variables alone
                    }
                }
            }
        }

        return env;
    }
}
