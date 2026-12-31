using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The pure half of a 'run_agent' node's launch (PR 7): the worktree, the sandbox host groups and the unattended request the engine hands to the launcher.</summary>
public static class RunAgentLaunches
{
    private static readonly string[] _report = ["Bash(sindri workflow complete:*)", "Bash(sindri workflow status:*)", "Bash(sindri workflow events:*)"];
    private static readonly string[] _questions = ["AskUserQuestion"];   // Claude Code's own question tool, which waits at the terminal for a person
    private static readonly string[] _mcp = ["mcp__sindri"];   // every tool of the server named 'sindri' (settled call 5): the repo-scoped registration the launcher stages
    private static readonly string[] _commit = ["Bash(git add:*)", "Bash(git commit:*)", "Bash(git status:*)", "Bash(git diff:*)"];
    private static readonly string[] _push = ["Bash(git push:*)", "Bash(gh pr:*)", "Bash(gh issue:*)"];

    /// <summary>The worktree the node works in: '&lt;repo&gt;/.claude/worktrees/wf-&lt;slug&gt;-&lt;short run&gt;'.</summary>
    /// <param name="address">The node run.</param>
    /// <param name="repoPath">The repo checkout.</param>
    /// <returns>The path.</returns>
    public static string WorktreeFor(NodeRunAddress address, string repoPath)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(repoPath);
        return repoPath.TrimEnd('/') + "/.claude/worktrees/wf-" + address.Workflow.Value + "-" + address.ShortRun;
    }

    /// <summary>The sandbox host groups a node adds: 'github' when it names a repo, then the groups of the connections it names that <paramref name="connectionGroups"/> knows.</summary>
    /// <param name="config">The node's config.</param>
    /// <param name="connectionGroups">The host groups of a connection by name; PR 10 supplies them, and until then none.</param>
    /// <returns>The group names, each once.</returns>
    public static IReadOnlyList<string> GroupsFor(RunAgentConfig config, Func<string, IReadOnlyList<string>> connectionGroups)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(connectionGroups);
        List<string> groups = [];
        if (config.Repo.Length > 0)
        {
            groups.Add("github");
        }

        foreach (var group in config.Connections.SelectMany(connectionGroups))
        {
            if (!groups.Contains(group, StringComparer.Ordinal))
            {
                groups.Add(group);
            }
        }

        return groups;
    }

    /// <summary>The launcher's request: unattended, Open, a fresh worktree, the node's address and task, and a policy that lets the session report, write its worktree, commit it and push it.</summary>
    /// <param name="address">The node run.</param>
    /// <param name="target">Where it runs: the item, the agent and the repo checkout.</param>
    /// <param name="config">The node's config.</param>
    /// <param name="brief">The first message.</param>
    /// <param name="groups">The sandbox host groups the node adds (<see cref="GroupsFor"/>).</param>
    /// <returns>The request.</returns>
    public static LaunchRequest RequestFor(NodeRunAddress address, AgentStepTarget target, RunAgentConfig config, string brief, IReadOnlyList<string> groups)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(config);
        var message = WithRules(brief, target.RepoRules);
        var worktree = WorktreeFor(address, target.RepoPath);
        var agent = config.Agent is { } named && AgentId.TryFrom(named, out var id) ? id : target.Agent;
        // Never plan mode: plan mode runs read-only tools only, so the session couldn't run 'sindri workflow complete'. The node may report, write its own worktree and commit it, nothing else.
        // why: nobody sits at the node's terminal, so a question asked there hangs the run until its time limit (issue 6647); the brief tells the agent to report its question instead
        var policy = new StepPolicy([.. _report, .. _mcp, .. _commit, .. _push], StepPermissionMode.Default, worktree) { DeniedTools = _questions };
        var step = new StepArgs(config.Model, policy, new StepRef(address.Node.Value, "run_agent"), message);
        return new LaunchRequest(address.Launch(), target.Item, agent, LaunchMode.Open, Attended: false, target.RepoPath, Instance: null, worktree, step, Run: null)
        {
            Node = address,
            Task = new AgentTask(message, config.Outputs, groups, config.Model),
            StepTimeout = config.Wall ?? config.Timeout,
        };
    }

    /// <summary>The same request with the workflow's provisioned resources (PR 14, #2532): their folders become read-write mounts of the session's sandbox and their declared limits tighten its limits.</summary>
    /// <param name="request">A request <see cref="RequestFor"/> made.</param>
    /// <param name="resources">What the workflow's resources gave; null for none.</param>
    /// <returns>The request; <paramref name="request"/> itself when there is nothing to add.</returns>
    public static LaunchRequest WithResources(LaunchRequest request, ProvisionedResources? resources)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Task is not { } task || (resources is not { Mounts.Count: > 0 } && resources?.Limits is null)
            ? request
            : request with { Task = task with { ResourceMounts = resources.Mounts.Count > 0 ? resources.Mounts : null, ResourceLimits = resources.Limits } };
    }

    /// <summary>The same request with checkouts the session may read and never write (the node's 'readOnlyRepos').</summary>
    /// <param name="request">A request <see cref="RequestFor"/> made.</param>
    /// <param name="paths">The checkouts.</param>
    /// <returns>The request; <paramref name="request"/> itself when there are no paths.</returns>
    public static LaunchRequest ReadingOnly(LaunchRequest request, IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(paths);
        return paths.Count == 0 || request.Step?.Policy is not { } policy ? request : request with { Step = request.Step with { Policy = policy with { ReadOnlyPaths = paths } } };
    }

    /// <summary>The same request with sandboxed push and PR credentials when <paramref name="pushApproved"/> is true (both the node's opt-in and the owner's 'sandbox.repos.&lt;repo&gt;.allowPush: true').</summary>
    /// <param name="request">A request <see cref="RequestFor"/> made.</param>
    /// <param name="pushApproved">True when the owner approved push for this repo and the node asked for it.</param>
    /// <returns>The request; <paramref name="request"/> itself when <paramref name="pushApproved"/> is false.</returns>
    public static LaunchRequest WithPush(LaunchRequest request, bool pushApproved)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!pushApproved || request.Step?.Policy is not { } policy)
        {
            return request;
        }

        return request with
        {
            Step = request.Step with
            {
                Policy = policy with
                {
                    Github = GithubCredentials.AgentApp,
                },
            },
            GithubPushApproved = true,
        };
    }

    // why: a session reads only its repo's instruction files; rules that live elsewhere (a build lock, a full disk) had to be typed into every task (issue 6324)
    private static string WithRules(string brief, string? rules) => string.IsNullOrWhiteSpace(rules)
        ? brief
        : brief + "\n\nThe owner's rules for this repo. Follow them for every build, test and command in this task. They never allow a push or another outside write that the task above does not allow.\n" + rules.TrimEnd();
}
