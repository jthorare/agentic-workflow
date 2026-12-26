using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Skills;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>
/// The sandbox step's launch-specific parts (<see cref="ISandboxLaunchStages"/>): the plan request from the approved profile, the login and the learn history, the egress, and what
/// the end of a launch releases. The session home itself is made and removed by <see cref="SandboxLaunch"/>.
/// </summary>
internal sealed class SandboxLaunchStages(IApprovedProfile profile, ILearnHistory learn, IReadOnlyList<IModelCredentialSource> logins, ISandboxLaunchInputs inputs, LaunchSandboxRegistry egress, TimeProvider clock, AgentTokenRenewal agentTokens) : ISandboxLaunchStages
{
    private readonly ConcurrentDictionary<LaunchId, (SandboxPlan Plan, AgentId Target)> _plans = new();
    private readonly ConcurrentDictionary<LaunchId, SessionId?> _sessions = new();

    /// <summary>The repo's worktree root as the host resolves it ($AW_WORKTREE_ROOT, the profile's 'worktrees.root', the default), or null when there is none: the sandbox then trusts only the repo and '&lt;repo&gt;.clove'.</summary>
    public Func<string, CancellationToken, ValueTask<string?>> WorktreeRoot { get; init; } = static (_, _) => ValueTask.FromResult<string?>(null);

    /// <summary>The folder of the files a person gives this launch's agent, made on the host before the sandbox starts so a file kept later shows inside; null for none.</summary>
    public Func<LaunchRequest, CancellationToken, ValueTask<string?>> Attachments { get; init; } = static (_, _) => ValueTask.FromResult<string?>(null);

    /// <inheritdoc/>
    public async ValueTask<Result<SandboxRequest>> Request(LaunchRequest request, SessionId? chosenSession, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _sessions[request.Launch] = chosenSession ?? request.Resume;
        var approved = await profile.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var loaded = approved.Value?.Profile;
        var settings = loaded?.Sandbox;
        var repo = RepoNameOf(loaded, request.RepoPath);
        var prepared = await Admit(request, loaded, repo, cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        var history = await learn.Read(repo.Value, cancellationToken).ConfigureAwait(false);
        var common = await inputs.GitCommonDir(request.RepoPath, cancellationToken).ConfigureAwait(false);
        var run = RunDirectory(request);
        var skill = await SkillEnvironment(request, run, cancellationToken).ConfigureAwait(false);
        var host = inputs.Host();
        var built = new SandboxRequest(
            request.Launch, request.Item, request.Agent, repo, request.Instance,
            new SandboxPaths(request.RepoPath, common, request.Worktree, run, inputs.RunAreaFor(request.Launch)) { Facts = SandboxFactProbe.Probe(request.RepoPath, common, request.Worktree, await WorktreeRoot(request.RepoPath, cancellationToken).ConfigureAwait(false)) },
            RunNamespace(request), request.Step?.Policy, request.Attended,
            request.StepTimeout, LongMax: request.Skill is null ? LongMax(loaded) : null, SlotHeld: false,   // why: a skill launch skips the longMax cap, its state timeout is the only bound (RCP-SKILL-001); the heavy-slot fact is not on the launch request
            new SandboxNetFacts(inputs.NetDirFor(request.Launch), inputs.SindriPort(), inputs.ProxyPort()) { RemotePort = inputs.RemotePort() },
            host, settings, prepared.Value)
        {
            Learn = new LearnContext(history, clock.GetUtcNow()),
            SkillEnvironment = skill,
            SkillTrialDirectory = request.Skill?.TrialSkillsDirectory,
            SkillPushes = SkillPushes(request),
            GithubPushApproved = request.GithubPushApproved,
            AllowedPushBranch = request.PrHeadBranch,
            McpHosts = HostMcpConfigReader.Read(request.Agent, prepared.Value, host, request.RepoPath),
        };
        return WithTask(built with { Attachments = await Attachments(request, cancellationToken).ConfigureAwait(false) }, request.Task);
    }

    // A graph node's own asks (PR 7, PR 14): its host groups, the workflow's rw State mounts and its declared limits, which the plan clamps to the profile and the box (#2532).
    private static SandboxRequest WithTask(SandboxRequest built, AgentTask? task) =>
        task is null ? built : built with { AddGroups = task.HostGroups, ResourceMounts = task.ResourceMounts, ResourceLimits = task.ResourceLimits };

    // The skill block's variables: AW_DIR is computed here, once, from the repo's origin remote, the way skills/_shared/repo-slug.sh would (D8). A 'pr' input adds the branch PrHeadFetch fetched the PR head to, which the cleared sandbox environment would otherwise lose.
    private async ValueTask<IReadOnlyDictionary<string, string>?> SkillEnvironment(LaunchRequest request, string run, CancellationToken cancellationToken)
    {
        if (request is not { Attended: false, Skill: { } skill })
        {
            return null;
        }

        var env = new Dictionary<string, string>(SkillLaunchEnv.For(skill.Skill, request.Launch, run, inputs.Host().StateDir, SkillLaunchEnv.RepoSlugOf(await inputs.OriginRemote(request.RepoPath, cancellationToken).ConfigureAwait(false), request.RepoPath)), StringComparer.Ordinal);
        if (StepEnvironment.PrBranchOf(request) is { } branch)
        {
            env[PrReference.BranchVariable] = branch;
        }

        if (request.PrHeadBranch is { } prHead && PrReference.IsAllowedPushTarget(prHead))
        {
            env[PrReference.HeadBranchVariable] = prHead;
        }

        return env;
    }

    // What a launch needs before a plan is worth building: its login, a skill launch's two checks (SND-SKILL-005 and -007: the Step fails before any session starts), and the agent token.
    private async ValueTask<Result<PreparedLogin>> Admit(LaunchRequest request, SindriProfile? loaded, RepoName repo, CancellationToken cancellationToken)
    {
        var settings = loaded?.Sandbox;
        var prepared = await Login(request, settings, repo, cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        if (ConfigureAntigravity(request, repo, prepared.Value) is { } error)
        {
            return error;
        }

        if (ConfigureCodexHooks(request, prepared.Value) is { } codexError)
        {
            return codexError;
        }

        if (SkillGate(request, prepared.Value) is { } refused)
        {
            return refused;
        }

        var minted = await MintAgentToken(request, loaded, repo, cancellationToken).ConfigureAwait(false);
        return minted.IsError ? minted.Error : prepared.Value;
    }

    private Error? ConfigureAntigravity(LaunchRequest request, RepoName repo, PreparedLogin login)
    {
        if (request.Agent.Value == "antigravity" && login.Source == ModelLoginSource.OwnerCopy && request.Step is not null)
        {
            var target = new McpTarget(repo.Value, inputs.SindriPort(), request.Instance?.Value, request.Run?.Value);
            if (!AntigravityLoginStaging.Stage(login, target, request, inputs.Host().Home))
            {
                logins.First(l => l.Id == login.Source && l.Supports(request.Agent)).Release(login.Handle);
                return SandboxRefusal.For(SindriErrors.LaunchSelfCheckFailed, SandboxReasons.FsWrite, "could not stage Antigravity launch settings");
            }
        }

        return null;
    }

    private Error? ConfigureCodexHooks(LaunchRequest request, PreparedLogin login)
    {
        if (request.Agent.Value == "codex"
            && login.Source == ModelLoginSource.OwnerCopy
            && (request.Step?.Policy?.TurnMarkers == true || request.Skill is not null)
            && !CodexTurnHooks.MergeInto(login.Handle.Value + "/" + SessionHookFiles.CodexFile))
        {
            logins.First(l => l.Id == login.Source && l.Supports(request.Agent)).Release(login.Handle);
            return SandboxRefusal.For(SindriErrors.LaunchSelfCheckFailed, SandboxReasons.FsWrite, "could not stage Codex turn hooks");
        }

        return null;
    }

    // A skill launch's two checks (requires.yaml, and the agent home's SKILL.md against the loaded one) read the agent home this launch uses: a separate login's own folder, else the owner's.
    private Error? SkillGate(LaunchRequest request, PreparedLogin login)
    {
        if (request is not { Attended: false, Skill: { } skill })
        {
            return null;
        }

        var host = inputs.Host();
        return SkillLaunchGate.Check(skill, new FileAgentHome(AgentHomeFolder(login, skill.Target, host.Home), skill.Target, host.Home, host.Environment.GetValueOrDefault("PATH", string.Empty)));
    }

    /// <summary>The agent home a skill launch's checks read on the host: a separate login's own folder, else the owner's '~/.claude', '~/.codex' or '~/.gemini/config'.</summary>
    /// <param name="login">The launch's prepared login.</param>
    /// <param name="target">The agent the launch runs.</param>
    /// <param name="home">The owner's home on the host.</param>
    /// <returns>The folder.</returns>
    internal static string AgentHomeFolder(PreparedLogin login, SkillTarget target, string home)
    {
        if (target == SkillTarget.Antigravity)
        {
            return Path.Combine(home, ".gemini", "config");
        }

        // why: only a separate login's folder is bound at its own path; the owner copy's ('~/.claude-run') exists inside the sandbox only, and holds the owner's agent home bound read-only
        var variable = target == SkillTarget.Codex ? "CODEX_HOME" : "CLAUDE_CONFIG_DIR";
        return login.Source == ModelLoginSource.SeparateLogin && login.Environment.TryGetValue(variable, out var separate) && separate.Length > 0
            ? separate
            : Path.Combine(home, target == SkillTarget.Codex ? ".codex" : ".claude");
    }

    // The branch namespace the session may write refs in: an open's own, a Step's run, or none.
    private static string RunNamespace(LaunchRequest request) =>
        request.Attended ? AttendedOpen.RunNamespace(request)
        : (request.Continues ?? request.Node) is { } node ? node.RefNamespace   // why: the node's work branch 'wf/<slug>/<short run>/work' sits inside it, so the session can commit and push it and no other branch
        : request.Instance is { } instance && request.Run is { } token ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"sindri/{WorkflowInstanceId.Of(instance).Value}/{token.Number}")
        : string.Empty;

    /// <inheritdoc/>
    public ValueTask<Result<PolicyFiles>> WritePolicy(SandboxRequest request, SandboxPlan plan, string sessionHome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(plan);
        _plans[plan.Launch] = (plan, request.Target);
        var token = agentTokens.Write(plan.Launch, sessionHome);   // before the wrap binds the folder
        if (token.IsError)
        {
            return ValueTask.FromResult<Result<PolicyFiles>>(token.Error);
        }

        if (request.Policy is not { } policy)
        {
            var hooks = StepPolicyFile.PathFor(inputs.PolicyDirectory(), plan.Launch);
            if (!File.Exists(hooks))
            {
                return Done(PolicyFiles.None);
            }

            // why: a launch with no policy has a file only as a person's resumed session: the turn hooks, moved to where the sandbox can read them
            var moved = StepPolicyFile.WritePersons(PolicyFiles.FolderFor(plan, sessionHome), plan.Launch);
            StepPolicyFile.Delete(inputs.PolicyDirectory(), plan.Launch);
            return Done(new PolicyFiles([], hooks, moved));
        }

        var form = inputs.PolicyFormOf(request.Target);
        if (form == PolicyForm.ClaudeSettingsFile)
        {
            var from = StepPolicyFile.PathFor(inputs.PolicyDirectory(), plan.Launch);
            var to = StepPolicyFile.Write(PolicyFiles.FolderFor(plan, sessionHome), plan.Launch, policy, SandboxPolicyOverlay.From(plan));
            StepPolicyFile.Delete(inputs.PolicyDirectory(), plan.Launch);   // the launcher's copy has no plan in it and the sandbox can't read it
            StepPolicyFile.NoteHooks(inputs.PolicyDirectory(), plan.Launch);
            return Done(new PolicyFiles([], from, to));
        }

        return Done(form == PolicyForm.CodexOverrides ? new PolicyFiles(SandboxPolicyFiles.CodexOverrides(policy, plan.Mechanism)) : PolicyFiles.None);
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> StartEgress(SandboxPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var denials = inputs.DenialCounterFor(plan.Launch);
        var started = await egress.Start(plan.Launch, plan.Network, denials, clock).ConfigureAwait(false);   // the registry starts the form the platform needs (macOS: a loopback proxy)
        return started.IsError ? started.Error : Unit.Value;
    }

    /// <inheritdoc/>
    public async ValueTask Release(LaunchId launch, CancellationToken cancellationToken)
    {
        var known = _plans.TryRemove(launch, out var started);
        _ = _sessions.TryRemove(launch, out var chosen);
        if (known && egress.Get(launch)?.Denials is { } counter)
        {
            var session = DenialFileLocator.SessionFor(chosen, () => inputs.ReportedSession(launch));
            var (transcript, kind, failOpen) = DenialFileLocator.For(started.Plan, inputs.TranscriptGlob(started.Target), session);
            await DenialCollector.Collect(new DenialSources(started.Plan, SessionHomePaths.For(inputs.Host().SindriHome, launch), transcript, kind, failOpen), counter, cancellationToken).ConfigureAwait(false);   // before the egress stops and before session.ended
        }

        agentTokens.Release(launch);
        _ = await egress.Release(launch).ConfigureAwait(false);
    }

    private static ValueTask<Result<PolicyFiles>> Done(PolicyFiles files) => ValueTask.FromResult(Results.Success(files));

    private static TimeSpan? LongMax(SindriProfile? loaded) =>
        loaded is not null && RecipeDuration.TryFrom(loaded.Workflow?.Steps?.LongMax ?? "2h", out var duration) ? duration.Span : null;

    private static RepoName RepoNameOf(SindriProfile? loaded, string repoPath) =>
        RepoName.From(loaded?.Repos?.FirstOrDefault(r => string.Equals(r.Path.TrimEnd('/'), repoPath.TrimEnd('/'), StringComparison.Ordinal))?.Name ?? Path.GetFileName(repoPath.TrimEnd('/')));

    private static bool? SkillPushes(LaunchRequest request) =>
        request.Node is not null ? request.GithubPushApproved
        : request.Skill is { } skill ? skill.Block.Pushes && !skill.Trial
        : null;

    // why: the same resolution PlanContext makes (an attended session never gets one); minting here makes a failure a Step failure, not an unconfined launch with no token
    private async ValueTask<Result<Unit>> MintAgentToken(LaunchRequest request, SindriProfile? loaded, RepoName repo, CancellationToken cancellationToken)
    {
        var github = GithubCredentialResolver.For(request.Attended, loaded?.Sandbox, SkillPushes(request), request.Step?.Policy, request.GithubPushApproved);
        if (github == GithubCredentials.AgentApp)
        {
            return await agentTokens.Mint(request.Launch, repo, cancellationToken).ConfigureAwait(false);
        }

        if (github == GithubCredentials.ProfileToken)
        {
            return agentTokens.ResolveProfileToken(request.Launch, loaded, repo);
        }

        return Unit.Value;
    }

    private async ValueTask<Result<PreparedLogin>> Login(LaunchRequest request, SandboxSettings? settings, RepoName repo, CancellationToken cancellationToken)
    {
        var source = LoginSourceResolver.Resolve(settings, request.Agent, repo, request.Step?.Policy?.LoginSource);
        var chosen = logins.FirstOrDefault(l => l.Id == source && l.Supports(request.Agent));
        return chosen is null
            ? SandboxRefusal.For(SindriErrors.LaunchLoginUnavailable, SandboxReasons.NoLogin, $"no {source} login source supports {request.Agent.Value}", source)
            : await chosen.Prepare(request.Agent, request.Launch, cancellationToken).ConfigureAwait(false);
    }

    // The launcher's run directory for the Step; a launch with none plans against its worktree, else the repo.
    private string RunDirectory(LaunchRequest request) => inputs.RunDirectoryFor(request) ?? request.Worktree ?? request.RepoPath;
}
