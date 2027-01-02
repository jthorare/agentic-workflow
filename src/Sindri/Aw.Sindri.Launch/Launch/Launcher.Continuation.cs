using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Whether an interrupted step may continue in its worktree (<see cref="IContinuationGuard"/>).</summary>
internal sealed partial class Launcher
{
    /// <inheritdoc/>
    public async ValueTask<string?> Refusal(LaunchId launch, NodeRunAddress origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(origin);
        var present = await parts.HostFor(false).Presence(new HostRef(HostKind.Tmux, SessionName(launch)), cancellationToken).ConfigureAwait(false);
        if (present != false)
        {
            return present is null ? "the session host can't say whether the earlier session is gone" : "the earlier session is still running";
        }

        if (parts.Processes is not { } processes || processes.Read(cancellationToken) is not { IsSuccess: true } table)
        {
            return "the process table can't be read, so an agent may still work in the step's worktree";
        }

        return WorktreeHolder(processes, table.Value, RunAgentLaunches.WorktreeFor(origin, string.Empty));   // "/.claude/worktrees/wf-<slug>-<run>", whatever the repo's path
    }

    // why: an agent whose folder can't be read may be the earlier one (issue 7215). Any other process's unknown folder says nothing: many can't be read
    private string? WorktreeHolder(Core.Sessions.IProcessTable processes, IReadOnlyList<Core.Sessions.ProcessEntry> table, string worktree)
    {
        foreach (var process in table)
        {
            var cwd = processes.Cwd(process.Pid);
            if (cwd is not null && (cwd.EndsWith(worktree, StringComparison.Ordinal) || cwd.Contains(worktree + "/", StringComparison.Ordinal)))
            {
                return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"process {process.Pid} ({process.Comm}) still works in the step's worktree");
            }

            if (cwd is null && Core.Sessions.AgentProcessRules.MayBe(process, parts.Catalog.All))
            {
                return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"process {process.Pid} ({process.Comm}) is an agent whose folder can't be read, so it may still work in the step's worktree");
            }
        }

        return null;
    }

    // why: a continuation may wait in the queue; an earlier agent's terminal can be back by the time it starts, so the check is made again here (#6198)
    private async ValueTask<string?> EarlierStillThere(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (request.Continues is not { } origin)
        {
            return null;
        }

        foreach (var earlier in request.EarlierSessions ?? [])
        {
            if (await Refusal(earlier, origin, cancellationToken).ConfigureAwait(false) is { } busy)
            {
                return busy;
            }
        }

        return null;
    }
}
