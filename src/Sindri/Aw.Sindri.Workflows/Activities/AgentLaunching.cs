using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Judge;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Blocks;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Workflow.Ids;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// What 'LaunchAgentStep' does (engine P8 D4, D8, D12): resolves the target, asks the launcher for the unattended session of <see cref="AgentLaunches.RequestFor"/>, records the outcome,
/// and reads the worktree's HEAD as the run's start. The launcher is idempotent per launch id, so a retry or a replay starts no second session.
/// </summary>
/// <param name="launcher">The launcher, waiting out a full session cap (SND-LAUNCH-020).</param>
/// <param name="placing">Where the Step runs, and for a challenger the drafter it differs from (#1008).</param>
/// <param name="recorder">Records 'launch.started' and 'launch.failed'.</param>
/// <param name="diff">Reads the start commit.</param>
/// <param name="catalog">The blocks' descriptors, for the Step's brief.</param>
/// <param name="inputs">What a launch reads beside the target: the pack bundles, the stored facts and the Steps' instructions.</param>
/// <param name="picker">Picks the model the session runs on (model-pick spec 5).</param>
internal sealed class AgentLaunching(AgentLaunchWaiting launcher, AgentPlacing placing, AgentLaunchRecorder recorder, IRunDiff diff, BlockCatalog catalog, AgentLaunchInputs inputs, ModelPicker picker)
{
    /// <summary>Launches the run's session.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The worktree and start commit, or the failure.</returns>
    public async Task<AgentLaunched> Launch(AgentLaunchRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var target = await placing.Place(run, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return Unplaced(target.Error);
        }

        var (where, drafter) = target.Value;
        var workspace = await WorkspaceOf(run, cancellationToken).ConfigureAwait(false);
        if (workspace.IsError)
        {
            return StepFailed(workspace.Error);
        }

        if (run.ModelProfile is { } profile)
        {
            return StepFailed("SND-LAUNCH-013", AgentModels.Refusal(profile));   // the launcher's own refusal of a model it can't express
        }

        var asked = await Request(run, where, workspace.Value, cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return StepFailed(asked.Error);
        }

        var chosen = await picker.Pick(new ModelPickWork(run, where, asked.Value.Request, asked.Value.Files, drafter), cancellationToken).ConfigureAwait(false);
        if (chosen.Refusal is { } refusal)
        {
            return new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.Park, refusal.Code, refusal.Message));   // SND-MODEL-003: no model is allowed, the owner fixes the cap or floor
        }

        return await Start(string.Equals(chosen.Model, asked.Value.Request.Step?.Model, StringComparison.Ordinal) ? asked.Value.Request : asked.Value.WithModel(chosen.Model), chosen.CanEscalate, cancellationToken).ConfigureAwait(false);
    }

    // Nothing was asked of the launcher, so there is no outcome to record; no agent may run a challenger (SND-LAUNCH-028) parks until the owner approves one.
    private static AgentLaunched Unplaced(Error error) =>
        string.Equals(error.Code, SindriErrors.LaunchNoUsableAgent.Code, StringComparison.Ordinal)
            ? new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.Park, error.Code, error.Message))
            : StepFailed(error);

    // Asks the launcher for the session and records the outcome; the worktree and start commit, or the failure.
    private async Task<AgentLaunched> Start(LaunchRequest request, bool canEscalate, CancellationToken cancellationToken)
    {
        var result = await launcher.Launch(request, cancellationToken).ConfigureAwait(false);
        if (AgentLaunched.Waits(result))
        {
            return AgentLaunched.StillWaiting(result as FailedLaunch);
        }

        switch (result)
        {
            case StartedLaunch started:
                await recorder.Started(request, started, cancellationToken).ConfigureAwait(false);
                var head = await diff.Head(request.Worktree!, cancellationToken).ConfigureAwait(false);   // why: RequestFor always names the worktree
                return new AgentLaunched(request.Worktree, head.IsError ? null : head.Value, Failure: null, request.Step?.Model, canEscalate, Agent: request.Agent.Value, RunDirectory: started.RunDirectory, Skill: await SkillWatchOf(request, started, cancellationToken).ConfigureAwait(false));   // a worktree with no HEAD leaves the diff signal unmeasured
            case FailedLaunch failed:
                await recorder.Failed(request, failed, cancellationToken).ConfigureAwait(false);
                return new AgentLaunched(Worktree: null, StartHead: null, AgentLaunchFailures.Of(failed));
            default:
                throw new InvalidOperationException($"the launcher answered {result.GetType().Name}");
        }
    }

    // What the watch of a skill block's session is given: the launch, the block to read its result against, the run directory the result file sits in and the folders its paths may lie in; null for every other Step.
    private async ValueTask<SkillWatch?> SkillWatchOf(LaunchRequest request, StartedLaunch started, CancellationToken cancellationToken)
    {
        if (request.Skill is not { } skill)
        {
            return null;
        }

        var work = request.Worktree ?? request.RepoPath;
        var directory = started.RunDirectory ?? work;
        var folders = inputs.ResultFolders is { } named ? await named.For(request.RepoPath, work, directory, cancellationToken).ConfigureAwait(false) : null;
        return new SkillWatch(request.Launch.Value, request.Item, skill.Skill, skill.Block, directory, inputs.Clock.GetUtcNow(), request.Instance?.Value, request.Step?.Ref.State, request.Run?.Number) { ResultFolders = folders };
    }

    // The launcher's request: the Step's brief and policy, its pack, and its declared read facts as files (read and scrubbed here); the failure when a fact can't be read.
    private async ValueTask<Result<PreparedLaunch>> Request(AgentLaunchRun run, AgentStepTarget target, string? workspace, CancellationToken cancellationToken)
    {
        var block = BlockId.From(run.Run.Step.Block);
        var descriptor = catalog.Find(block);
        var facts = await StepFactFiles.Build(new FactFileStep(descriptor, run.Subject), run.Facts, inputs.Contents, inputs.Scrubber, cancellationToken).ConfigureAwait(false);
        if (facts.IsError)
        {
            return facts.Error;
        }

        var seed = workspace is null ? null : await SeedOf(run, cancellationToken).ConfigureAwait(false);
        var skill = await SkillLaunches.Of(run, block, target.Agent, inputs, cancellationToken).ConfigureAwait(false);
        if (skill.IsError)
        {
            return skill.Error;
        }

        var extras = new AgentLaunchExtras(Told(block), workspace, facts.Value, run.Model, seed) { Skill = skill.Value, StepTimeout = run.StepTimeout };
        return new PreparedLaunch(AgentLaunches.RequestFor(run.Run, target, descriptor, extras), Files(facts.Value), model => AgentLaunches.RequestFor(run.Run, target, descriptor, extras with { Model = model }));
    }

    // The commit a phase workspace was seeded at, from the stored 'fact:lineContext' (sandbox spec 3.8); null when the instance has none or it holds no valid base, and the prepare is then skipped, never read from the worktree's HEAD.
    private async ValueTask<string?> SeedOf(AgentLaunchRun run, CancellationToken cancellationToken)
    {
        if (run.Facts is null || !run.Facts.TryGetValue(FactKey.From("fact:lineContext"), out var stored))
        {
            return null;
        }

        var read = await inputs.Contents.Read(stored, cancellationToken).ConfigureAwait(false);
        return read.IsError ? null : PhaseSeed.BaseOf(System.Text.Encoding.UTF8.GetString(read.Value.Span));
    }

    // The files the model-pick question shows: the written facts, each as path and text.
    private static List<PickFileText> Files(IReadOnlyDictionary<string, string>? facts) =>
    [
        .. facts?.Select(static f => new PickFileText(f.Key, f.Value)) ?? [],
    ];

    private static AgentLaunched StepFailed(Error error) => StepFailed(error.Code, error.Message);

    private static AgentLaunched StepFailed(string code, string message) => new(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, code, message));

    // What the Step is told to do (its instructions), after the brief's first line; null when it has none.
    private IReadOnlyList<string>? Told(BlockId block) => inputs.Instructions.FirstOrDefault(i => i.IsFor(block))?.Lines;

    /// <summary>The worktree path the stored 'fact:workspace' holds; null when the Step reads none.</summary>
    private async Task<Result<string?>> WorkspaceOf(AgentLaunchRun run, CancellationToken cancellationToken)
    {
        if (run.Workspace is not { } stored)
        {
            return (string?)null;
        }

        var path = await PhaseWorkspace.PathOf(inputs.Contents, stored, cancellationToken).ConfigureAwait(false);
        return path.IsError ? path.Error : path.Value;
    }
}
