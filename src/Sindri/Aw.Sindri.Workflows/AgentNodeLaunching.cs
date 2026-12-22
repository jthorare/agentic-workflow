using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Worktrees;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// What 'LaunchAgentNode' does (PR 7): reads the node, interpolates its config, resolves the repo and the agent from the profile, asks the launcher for the unattended session of
/// <see cref="RunAgentLaunches.RequestFor"/> in a fresh worktree on the node's branch, records the outcome, and reads the worktree's HEAD as the node's start. The launch id is the node run's,
/// so a retry or a replay starts no second session.
/// </summary>
/// <param name="reading">Reads the run, the node's config and its prompt with every reference fenced as untrusted (#2447).</param>
/// <param name="workflows">Where the workflow's declared resources are read from.</param>
/// <param name="approved">The live profile: the repos and the default agent.</param>
/// <param name="starting">Asks the launcher for the session and records the outcome.</param>
/// <param name="provisioner">Makes the workflow's declared resources exist before the session starts; null on a build with none.</param>
/// <param name="claims">Names the other worktree that already changes a Terraform root the launch's worktree changes (SND-WT-011); null skips the check.</param>
internal sealed class AgentNodeLaunching(AgentNodeReading reading, IWorkflowStore workflows, IApprovedProfile approved, AgentLaunchStart starting, IResourceProvisioner? provisioner = null, ITerraformClaims? claims = null)
{
    private readonly GraphResourceEnsurer _resources = new(provisioner, workflows);

    /// <summary>Launches the node run's session.</summary>
    /// <param name="node">The node run.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The worktree and start commit, or the failure, or that the session cap made it wait.</returns>
    public async Task<AgentNodeLaunched> Launch(AgentNodeRef node, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        var read = await reading.Read(node, cancellationToken).ConfigureAwait(false);
        var row = read.Run;
        var config = read.Config;
        var input = StoredJson.Fit(config.ToJsonString());   // why: a big interpolated prompt would go into Temporal history raw and pass its 2 MB limit; the row keeps the fitted text (#3486)
        if (StoredJson.ReadFailure(read.Scope, read.CutNode) is { } unreadable)
        {
            return Failed(read.CutNode is null ? input : new Fitted("{}", Cut: false), unreadable);   // why: a cut or blocked output the references read, or the list a loop needs
        }

        var parsed = RunAgentConfig.Parse(config);
        if (parsed.IsError)
        {
            return Failed(input, parsed.Error);
        }

        var address = NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex);
        if (GraphTestWalk.StubAgent(row))
        {
            return new AgentNodeLaunched(new AgentLaunched(Worktree: null, StartHead: null, Failure: null), input.Text, parsed.Value.Timeout, InputCut: input.Cut, TestOutput: GraphTestWalk.AgentOutput(parsed.Value, address.WorkBranch));
        }

        var placed = await Place(parsed.Value, row, cancellationToken).ConfigureAwait(false);
        if (placed.IsError)
        {
            return Failed(input, placed.Error);
        }

        var request = BuildRequest(read, node, address, parsed.Value, placed.Value);
        var continued = ContinuedStep.Of(row.Trigger, node.Node, node.ItemIndex);
        request = continued?.Apply(request) ?? request;
        if (await TerraformClaimed(request, cancellationToken).ConfigureAwait(false) is { } claimed)
        {
            return Failed(input, claimed);
        }

        // why: idempotent; the workflow's database and disk folders and its declared sandbox size reach the session's plan (#2532), made after the ended check so a retry never fails on them
        var launched = await starting.Start(request, ct => _resources.Ensure(row.WorkflowId, read.Spec, ct), cancellationToken).ConfigureAwait(false);
        return new AgentNodeLaunched(launched, input.Text, parsed.Value.Timeout, InputCut: input.Cut) { Branch = continued?.Origin.WorkBranch };
    }

    /// <summary>Starts an ended node's agent again with its saved context (issue 5555): the same worktree, policy and model as its launch, under the follow-up launch id.</summary>
    /// <param name="node">The node run.</param>
    /// <param name="launch">The follow-up launch id.</param>
    /// <param name="session">The ended session to resume.</param>
    /// <param name="line">What the agent is told.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The launch's outcome.</returns>
    public async Task<AgentLaunched> Resume(AgentNodeRef node, LaunchId launch, SessionId session, string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        var read = await reading.Read(node, cancellationToken).ConfigureAwait(false);
        var parsed = RunAgentConfig.Parse(read.Config);
        var placed = parsed.IsError ? parsed.Error : await Place(parsed.Value, read.Run, cancellationToken).ConfigureAwait(false);
        if (placed.IsError)
        {
            return new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, placed.Error.Code, placed.Error.Message));
        }

        var request = BuildRequest(read, node, NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex), parsed.Value, placed.Value);
        request = request with
        {
            Launch = launch,
            Mode = LaunchMode.Resume,
            Resume = session,
            Step = request.Step is { } step ? step with { Brief = line } : null,
            Task = request.Task is { } task ? task with { Brief = line } : null,
        };
        return await starting.Start(request, ct => _resources.Ensure(read.Run.WorkflowId, read.Spec, ct), cancellationToken).ConfigureAwait(false);
    }

    // SND-WT-011: fails open, like every part of the radar: no port, no data for the folder or a failed read lets the launch go on
    private async ValueTask<Error?> TerraformClaimed(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (claims is null || request.Worktree is not { } worktree || await claims.Conflict(worktree, cancellationToken).ConfigureAwait(false) is not { } claim)
        {
            return null;
        }

        var root = claim.Root.Length == 0 ? "the repo root" : claim.Root;
        return SindriErrors.WorktreeTerraformRootClaimed.With($"{root} is a Terraform root that {string.Join(", ", claim.Holders)} already changes (fix: wait for that worktree to merge or be released)");
    }

    private static LaunchRequest BuildRequest(AgentNodeRead read, AgentNodeRef node, NodeRunAddress address, RunAgentConfig parsed, Placed placed)
    {
        var task = read.Prompt is { } fenced ? parsed with { Prompt = fenced } : parsed;
        var token = RunAgentWire.TokenOf(read.Spec, node.Node, node.ItemIndex) ?? throw new ApplicationFailureException($"the spec has no node '{node.Node.Value}'", nonRetryable: true);
        var brief = RunAgentBrief.Render(address, token, task);
        var pushApproved = parsed.AllowPush && placed.RepoAllowsPush && !string.Equals(read.Run.Mode, WorkflowRunMode.Test, StringComparison.Ordinal);
        var groups = RunAgentLaunches.GroupsFor(parsed, static _ => []);   // why: a connection's host group comes with the connection presets (PR 10); until then only the repo's 'github' applies
        return RunAgentLaunches.WithPush(
            RunAgentLaunches.ReadingOnly(RunAgentLaunches.RequestFor(address, placed.Target, parsed, brief, groups), placed.ReadOnlyPaths),
            pushApproved);
    }

    /// <summary>The repo checkout, the agent and the read-only checkouts from the live profile; the run's item, or one made from the run's id when it has none. A 'run_skill' node is placed the same way.</summary>
    /// <param name="config">The node's config.</param>
    /// <param name="row">The run.</param>
    /// <param name="cancellationToken">Cancels the profile read.</param>
    /// <returns>Where the session runs, or why it can't.</returns>
    internal async ValueTask<Result<Placed>> Place(RunAgentConfig config, WorkflowRun row, CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        var profile = latest.Value?.Profile;
        if (RepoPath(profile, config.Repo) is not { } path)
        {
            return SindriErrors.LaunchRepoMissing.With($"the node's repo '{config.Repo}' is not in the profile's repos (fix: add it)");
        }

        var agent = AgentOf(profile, config);
        var readOnly = ReadOnlyPaths(profile, config);
        if (agent.IsError || readOnly.IsError)
        {
            return agent.IsError ? agent.Error : readOnly.Error;
        }

        return new Placed(new AgentStepTarget(row.ItemId ?? ItemOf(row.Id.Value), agent.Value, path, RepoName.TryFrom(config.Repo, out var repo) ? repo : null), readOnly.Value, RepoAllowsPush(profile, config.Repo));
    }

    private static bool RepoAllowsPush(SindriProfile? profile, string repo) =>
        profile?.Sandbox?.Repos?.TryGetValue(repo, out var repoSettings) == true && repoSettings.AllowPush == true;

    private static Result<AgentId> AgentOf(SindriProfile? profile, RunAgentConfig config)
    {
        if (config.Agent is { } named && AgentId.TryFrom(named, out var chosen))
        {
            return chosen;
        }

        return profile?.Workflow?.Agent?.Target is { } target
            ? target
            : SindriErrors.LaunchAgentMissing.With("the node names no agent and the profile has no workflow.agent.target (fix: set one)");
    }

    private static Result<IReadOnlyList<string>> ReadOnlyPaths(SindriProfile? profile, RunAgentConfig config)
    {
        List<string> paths = [];
        foreach (var name in config.ReadOnlyRepos)
        {
            if (RepoPath(profile, name) is not { } readable)
            {
                return SindriErrors.LaunchRepoMissing.With($"the node's read-only repo '{name}' is not in the profile's repos (fix: add it)");
            }

            paths.Add(readable);
        }

        return paths;
    }

    private static string? RepoPath(SindriProfile? profile, string name) =>
        profile?.Repos?.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.Ordinal))?.Path;

    // why: a run no item started has no item id, and a launch needs one; the id is made from the run's, so a replay makes the same one
    private static ItemId ItemOf(string run) =>
        ItemId.From("ITM-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("graph-run:" + run)))[..32]);

    private static AgentNodeLaunched Failed(Fitted input, Error error) =>
        new(new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, error.Code, error.Message)), input.Text, TimeSpan.Zero, InputCut: input.Cut);

    /// <summary>Where a node's session runs and the checkouts it may only read.</summary>
    /// <param name="Target">The item, the agent and the repo checkout.</param>
    /// <param name="ReadOnlyPaths">The checkouts it may read and never write.</param>
    /// <param name="RepoAllowsPush">Whether the owner set 'sandbox.repos.&lt;repo&gt;.allowPush: true' in the live profile.</param>
    internal sealed record Placed(AgentStepTarget Target, IReadOnlyList<string> ReadOnlyPaths, bool RepoAllowsPush = false);
}
