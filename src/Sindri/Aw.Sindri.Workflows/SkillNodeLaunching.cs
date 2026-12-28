using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// What 'LaunchSkillNode' does (#4915): reads the 'run_skill' node, finds its loaded skill block, fills the block's inputs (a text input that reads a reference is fenced as untrusted and handed over only as
/// '&lt;key&gt;.json' in the run directory), places it as a 'run_agent' node is placed, and asks the launcher for a session whose seed is the skill's invocation alone. A test run without agents starts nothing:
/// the node gets a fenced stand-in. The launch id is the node run's, so a retry or a replay starts no second session.
/// </summary>
/// <param name="reading">Reads the run, the node's interpolated config and its scope.</param>
/// <param name="placing">Places the session: the repo checkout and the agent from the live profile.</param>
/// <param name="workflows">Where the workflow's declared resources are read from.</param>
/// <param name="skills">The skill blocks this process loaded.</param>
/// <param name="model">Fences a value as untrusted, as the 'prompt' block does.</param>
/// <param name="starting">Asks the launcher for the session and records the outcome.</param>
/// <param name="provisioner">Makes the workflow's declared resources exist before the session starts; null on a build with none.</param>
internal sealed class SkillNodeLaunching(AgentNodeReading reading, AgentNodeLaunching placing, IWorkflowStore workflows, ISkillBlocks skills, IGraphModelPort model, AgentLaunchStart starting, IResourceProvisioner? provisioner = null)
{
    private readonly GraphResourceEnsurer _resources = new(provisioner, workflows);

    /// <summary>Optional forge resolver for PR-scoped skill runs' head branch names.</summary>
    internal SkillPrResolver? PrResolver { get; init; }

    /// <summary>Names the folders a result's path outputs may lie in; null on a box with no sandbox.</summary>
    internal ISkillResultFolders? ResultFolders { get; init; }

    private SkillPrResolver Resolver => PrResolver ?? new SkillPrResolver(pulls: null, forgeRepos: null);

    /// <summary>Launches the node run's session, or answers the stand-in of a test run.</summary>
    /// <param name="node">The node run.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The launch's outcome and what the result watch needs.</returns>
    public async Task<SkillNodeLaunched> Launch(AgentNodeRef node, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        var read = await reading.Read(node, cancellationToken).ConfigureAwait(false);
        var input = StoredJson.Fit(read.Config.ToJsonString());
        if (StoredJson.ReadFailure(read.Scope, read.CutNode) is { } unreadable)
        {
            return Failed(read.CutNode is null ? input : new Fitted("{}", Cut: false), unreadable);
        }

        var prepared = Prepare(read, node);
        if (prepared.IsError)
        {
            return Failed(input, prepared.Error);
        }

        var address = NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex);
        return StandIn(read.Run, prepared.Value.Loaded, prepared.Value.Config, address) is { } test
            ? test with { Started = test.Started with { Input = input.Text, InputCut = input.Cut } }
            : await Start(read, prepared.Value, address, input, cancellationToken).ConfigureAwait(false);
    }

    // The node's parsed config, its loaded skill block and the input values, or why the node can't run.
    private Result<Prepared> Prepare(AgentNodeRead read, AgentNodeRef node)
    {
        var parsed = RunSkillConfig.Parse(read.Config);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        if (skills.Loaded.FirstOrDefault(b => string.Equals(b.Manifest.Name, parsed.Value.Skill, StringComparison.Ordinal)) is not { } loaded)
        {
            return SindriErrors.RequestInvalid.With($"the skill block '{parsed.Value.Skill}' is not loaded (fix: check 'sindri skills' for the reason, then fix that skill's block.yaml)");
        }

        var raw = read.Spec.Nodes.FirstOrDefault(n => n.Id == node.Node)?.Config ?? throw new ApplicationFailureException($"the spec has no node '{node.Node.Value}'", nonRetryable: true);
        var values = Inputs(loaded.Manifest, raw["inputs"] as JsonObject ?? [], parsed.Value, read.Scope.Lookup, model.Untrusted);
        if (values.IsError)
        {
            return values.Error;
        }

        return new Prepared(node, parsed.Value, loaded, values.Value.Text, values.Value.FileOnly);
    }

    // Places the session as a 'run_agent' session is placed and asks the launcher for it.
    private async Task<SkillNodeLaunched> Start(AgentNodeRead read, Prepared prepared, NodeRunAddress address, Fitted input, CancellationToken cancellationToken)
    {
        var agentConfig = await AgentConfigFor(prepared, address, cancellationToken).ConfigureAwait(false);
        if (agentConfig.IsError)
        {
            return Failed(input, agentConfig.Error);
        }

        input = agentConfig.Value.Told(read.Config) ?? input;
        var planned = await Plan(read, prepared, agentConfig.Value.Run, address, cancellationToken).ConfigureAwait(false);
        if (planned.IsError)
        {
            return Failed(input, planned.Error);
        }

        var (request, repoPath, item, pushApproved, continued) = planned.Value;
        request = request with { ByOrder = agentConfig.Value.Chosen is not null };
        var launched = await starting.Start(request, ct => _resources.Ensure(read.Run.WorkflowId, read.Spec, ct), cancellationToken).ConfigureAwait(false);
        var watch = launched.Failure is null && !launched.Waiting
            ? await WatchOf(read, prepared, planned.Value, launched.RunDirectory, cancellationToken).ConfigureAwait(false)
            : null;
        return new SkillNodeLaunched(new AgentNodeLaunched(launched, input.Text, prepared.Config.Timeout, InputCut: input.Cut) { Branch = continued?.Origin.WorkBranch }, watch, Publication: pushApproved ? PublicationOf(prepared, repoPath) : null);
    }

    // What the result watch of the node's session is given; its result's paths may lie in the folders named here (issue 4967).
    private async ValueTask<SkillWatch> WatchOf(AgentNodeRead read, Prepared prepared, Planned planned, string? runDirectory, CancellationToken cancellationToken)
    {
        var (request, item) = (planned.Request, planned.Item);
        var work = request.Worktree ?? request.RepoPath;
        var directory = runDirectory ?? work;
        var folders = ResultFolders is { } named ? await named.For(request.RepoPath, work, directory, cancellationToken).ConfigureAwait(false) : null;
        return new SkillWatch(request.Launch.Value, item, prepared.Loaded.Skill, prepared.Loaded.Manifest, directory, read.Run.StartedAt)
        {
            ReportVersion = prepared.Config.ReportVersion,
            Asks = new SkillQuestionTarget(prepared.Node.Run, prepared.Node.Node, prepared.Node.ItemIndex > 0 ? prepared.Node.ItemIndex : null),
            ResultFolders = folders,
        };
    }

    // The node's config as a 'run_agent' config; a continuation first stops the earlier session and takes the other agent.
    private async Task<Result<StepAgent>> AgentConfigFor(Prepared prepared, NodeRunAddress address, CancellationToken cancellationToken)
    {
        var config = prepared.Config;
        var agentConfig = new RunAgentConfig(config.Repo, [], config.Agent, Prompt: string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), config.Timeout, config.Connections, Wall: null);
        if (!prepared.Node.Pivot)
        {
            return await placing.AgentFor(agentConfig, prepared.Node, cancellationToken).ConfigureAwait(false);
        }

        return await placing.StopFirst(prepared.Node.After is { } after ? LaunchId.From(after) : address.Launch(), cancellationToken).ConfigureAwait(false) is { } running
            ? running
            : new StepAgent(agentConfig with { Agent = AgentNodeLaunching.PivotAgent(prepared.Node.From) });
    }

    // The launch request and what the result watch needs from the placement.
    private async Task<Result<Planned>> Plan(AgentNodeRead read, Prepared prepared, RunAgentConfig agentConfig, NodeRunAddress address, CancellationToken cancellationToken)
    {
        var placed = await placing.Place(agentConfig, read.Run, cancellationToken).ConfigureAwait(false);
        if (placed.IsError)
        {
            return placed.Error;
        }

        var launch = prepared.Loaded.LaunchWith(SkillLaunches.TargetOf(placed.Value.Target.Agent), prepared.Text) with { FileOnly = prepared.FileOnly };
        var pushApproved = PushApproved(prepared, launch, placed.Value, read.Run);
        var repoPath = placed.Value.Target.RepoPath;
        var branch = await Resolver.ResolveForLaunch(repoPath, prepared.Text, cancellationToken).ConfigureAwait(false);
        if (branch.IsError)
        {
            return branch.Error;
        }

        var request = RunSkillLaunches.RequestFor(address, placed.Value.Target, agentConfig, launch, pushApproved) with { PrHeadBranch = branch.Value };
        var continued = ContinuedStep.Of(read.Run.Trigger, address.Node, address.ItemIndex);
        request = continued?.Apply(request) ?? request;
        if (prepared.Node.Pivot)
        {
            request = HandedOff(request, address, prepared.Node);
        }

        return new Planned(request, repoPath, placed.Value.Target.Item, pushApproved, continued);
    }

    private static bool PushApproved(Prepared prepared, SkillLaunch launch, AgentNodeLaunching.Placed placed, WorkflowRun run) =>
        prepared.Loaded.Manifest.Pushes && !launch.Trial && placed.RepoAllowsPush && !string.Equals(run.Mode, WorkflowRunMode.Test, StringComparison.Ordinal);

    private static LaunchRequest HandedOff(LaunchRequest request, NodeRunAddress address, AgentNodeRef node)
    {
        var handoff = "\n\n" + AgentNodeLaunching.Handoff(node).Render();
        return request with
        {
            Launch = address.PivotLaunch(),
            Step = request.Step is { } step ? step with { Brief = step.Brief + handoff } : null,
            Task = request.Task is { } task ? task with { Brief = task.Brief + handoff } : null,
        };
    }

    // The one skill whose success claims a change to the PR. Asked only of a launch that may push: a trial, a test run and a repo that forbids pushes have no push to wait for.
    private static PrPublication? PublicationOf(Prepared prepared, string repoPath) =>
        string.Equals(prepared.Loaded.Manifest.Name, "address-review", StringComparison.Ordinal)
        && prepared.Text.TryGetValue(PrReference.InputKey, out var pr)
        && PrReference.Number(pr) is { IsError: false } number
            ? new PrPublication(repoPath, number.Value)
            : null;

    private sealed record Prepared(AgentNodeRef Node, RunSkillConfig Config, LoadedSkillBlock Loaded, Dictionary<string, string> Text, HashSet<string> FileOnly);

    private sealed record Planned(LaunchRequest Request, string RepoPath, ItemId Item, bool PushApproved, ContinuedStep? Continued);

    // A test run starts an agent only when asked ('--with-agents'); otherwise the node says what it would have run and hands on a placeholder per output, so the walk goes on as on the success outcome.
    /// <summary>A test run's stand-in, or null when the node starts a session.</summary>
    /// <param name="row">The run.</param>
    /// <param name="loaded">The skill block.</param>
    /// <param name="config">The node's config.</param>
    /// <param name="address">The node run.</param>
    /// <returns>The stand-in, or null.</returns>
    internal static SkillNodeLaunched? StandIn(WorkflowRun row, LoadedSkillBlock loaded, RunSkillConfig config, NodeRunAddress address)
    {
        if (!GraphTestWalk.StubAgent(row))
        {
            return null;
        }

        var output = new JsonObject();
        foreach (var declared in loaded.Manifest.Outputs)
        {
            output[declared.Key] = $"(test) {declared.Key}";
        }

        var success = loaded.Manifest.Outcomes.Success;
        output["outcome"] = success;
        output["status"] = "succeeded";
        output["branch"] = address.WorkBranch;
        output["commit"] = string.Empty;
        output["sessionId"] = null;
        output["usage"] = new JsonObject { ["tokens"] = 0, ["emptyDiff"] = true };
        output["would"] = new JsonArray($"would have: run skill {config.Skill} in {config.Repo} with {string.Join(", ", config.Inputs.Keys.Order(StringComparer.Ordinal))}");
        var started = new AgentNodeLaunched(new AgentLaunched(Worktree: null, StartHead: null, Failure: null), Input: null, config.Timeout);
        return new SkillNodeLaunched(started, Watch: null, output.ToJsonString(GraphTestWalk.Readable), ["out", success]);
    }

    // The block's input values: a literal as written; a text input that reads a reference has every value fenced as untrusted and is only ever handed over as its file; a path that reads one must still be one absolute path.
    /// <summary>The block's input values (#4915).</summary>
    /// <param name="block">The skill block.</param>
    /// <param name="raw">The node's 'inputs' as written, before interpolation.</param>
    /// <param name="config">The node's interpolated config.</param>
    /// <param name="lookup">Reads a reference in the node's scope.</param>
    /// <param name="untrusted">Fences a value from outside.</param>
    /// <returns>The values by key and the keys the seed must hand over only as files, or why an input can't be used.</returns>
    internal static Result<(Dictionary<string, string> Text, HashSet<string> FileOnly)> Inputs(SkillBlockManifest block, JsonObject raw, RunSkillConfig config, Func<string, JsonNode?> lookup, Func<string, string, string> untrusted)
    {
        var text = new Dictionary<string, string>(StringComparer.Ordinal);
        var fileOnly = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in block.Inputs)
        {
            if (!config.Inputs.TryGetValue(input.Key, out var value))
            {
                continue;
            }

            var written = raw[input.Key] is JsonValue rawValue && rawValue.TryGetValue<string>(out var w) ? w : value;
            var dynamic = written.Contains("{{", StringComparison.Ordinal);
            if (dynamic && input.Type == SkillValueType.Text)
            {
                text[input.Key] = FencedPrompt.Render(written, lookup, untrusted);
                _ = fileOnly.Add(input.Key);
            }
            else if (dynamic && input.Type == SkillValueType.Path && PathProblem(value) is { } problem)
            {
                return SindriErrors.GraphBlockFailed.With($"run_skill's input '{input.Key}' {problem}");
            }
            else
            {
                text[input.Key] = value;
            }
        }

        return (text, fileOnly);
    }

    private static string? PathProblem(string path) =>
        !path.StartsWith('/') ? "read a value that is not an absolute path"
        : path.Any(char.IsControl) ? "read a path with a control character or a newline"
        : null;

    private static SkillNodeLaunched Failed(Fitted input, Error error) =>
        new(new AgentNodeLaunched(new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, error.Code, error.Message)), input.Text, TimeSpan.Zero, InputCut: input.Cut), Watch: null);
}
