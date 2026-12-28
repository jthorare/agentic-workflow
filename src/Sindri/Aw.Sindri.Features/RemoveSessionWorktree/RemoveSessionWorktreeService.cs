using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.RemoveSessionWorktree;

/// <summary>
/// Removes the one-off worktree of a session (agents spec §15.8): only a path a start of this act id recorded can be removed, and 'git worktree remove' never gets --force. A tree with changes, an act id no start
/// recorded, a start that made no worktree and a session whose agent still runs are SND-AGENT-018; the message carries the 'git status' summary when there is one.
/// It runs without the command gate (issue 5497): git takes as long as the tree is big, and nothing here writes under the gate. Once git deletes, nothing ends it: not the caller, and a stop of the process only answers the caller. Meanwhile the
/// tree is marked (<see cref="WorktreeRemovals"/>), so a second remove of it and a 'sindri worktree create' in its folder are refused.
/// </summary>
/// <param name="book">The stored starts.</param>
/// <param name="worktrees">Removes the worktree.</param>
/// <param name="callers">The caller: a person or an agent session may remove it.</param>
/// <param name="panes">Whether the session still runs: a running agent keeps its worktree (#3466).</param>
/// <param name="gate">Its stop token, which ends the wait for git and never git; the gate itself is not taken.</param>
/// <param name="removals">The trees a remove is working on.</param>
internal sealed class RemoveSessionWorktreeService(IStartedSessions book, IOneOffWorktrees worktrees, ICallerContextAccessor callers, ISessionPanes panes, ICommandGate gate, WorktreeRemovals removals) : IService<RemoveSessionWorktreeRequest, RemovedWorktree>
{
    public async ValueTask<Result<RemovedWorktree>> Handle(RemoveSessionWorktreeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.Human or CallerClass.Session })
        {
            return SindriErrors.AuthRefused.With("removing a worktree is for a person or an agent session: use the app or 'sindri agents worktree remove'");
        }

        var found = await book.Find(request.ActId, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var stored = found.Value;
        if (stored?.Worktree is not { } path)
        {
            return SindriErrors.AgentWorktreeKept.With(stored is null
                ? $"no start recorded the act id {request.ActId.Value}, so there is no worktree of it to remove"
                : "that start made no worktree");
        }

        if (await Running(request.ActId, path, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        var id = WorktreeId.From(WorktreeNames.IdOf(path));
        if (!removals.TryBegin(id))
        {
            return SindriErrors.AgentWorktreeKept.With(string.Create(CultureInfo.InvariantCulture, $"{path} is being removed since {removals.Since(id)?.UtcDateTime:HH:mm:ss} UTC (git is deleting it); wait for that remove to end"));
        }

        try
        {
            return await Delete(request.ActId, path).ConfigureAwait(false);
        }
        finally
        {
            removals.End(id);
        }
    }

    // why: a running agent keeps its worktree, and so does one that tmux does not answer for
    private async ValueTask<Error?> Running(ActId actId, string path, CancellationToken cancellationToken)
    {
        var running = await panes.Running(new HostRef(HostKind.Tmux, "sindri-" + actId.Value), cancellationToken).ConfigureAwait(false);
        if (running == false)
        {
            return null;
        }

        return SindriErrors.AgentWorktreeKept.With(running is null
            ? $"can't tell if sindri-{actId.Value} is still running: tmux did not answer; {path} stays (try again)"
            : $"session still running: end sindri-{actId.Value} first, then remove {path}");
    }

    // why no caller token: a git that is killed while it deletes leaves a folder without '.git' that nothing can check (issue 5497)
    private async ValueTask<Result<RemovedWorktree>> Delete(ActId actId, string path)
    {
        var removed = await WorktreeRemovals.UntilStop(worktrees.Remove(path, CancellationToken.None), path, gate.Stopping).ConfigureAwait(false);
        if (removed.IsSuccess)
        {
            return new RemovedWorktree(actId, path);
        }

        if (removed.Error.Code == SindriErrors.CommandBusy.Code)
        {
            return removed.Error;   // the process stops and git goes on: the tree is not kept
        }

        var summary = await worktrees.StatusSummary(path, CancellationToken.None).ConfigureAwait(false);
        return SindriErrors.AgentWorktreeKept.With(summary.Length > 0 ? $"{path} has changes:\n{summary}{TrackedWorktreeRemoval.MoreLines(removed.Error.Message)}" : $"{path}: {removed.Error.Message}");
    }
}
