using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>
/// The two steps of a create that take the command gate (issue 5975); git runs between them, outside the gate, so a slow 'git worktree add' never makes another command fail SND-API-009.
/// 1. <see cref="Admit"/>, under the gate: the registry is read, the caller and the quotas are checked, and the folder is claimed (<see cref="WorktreeCreations"/>). A folder another create holds
///    is waited for outside the gate and asked again; a folder a remove is deleting is SND-WT-007.
/// 2. <see cref="Track"/>, under the gate again: the record is written and the boards are told. The tree is there by then, so the write does not end with its caller.
/// The claim is given back with <see cref="Release"/> when the create ends, however it ends. It lives in memory: a process that dies leaves no claim, and a tree git left half-made is what the next
/// create finds on disk, as before.
/// </summary>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
/// <param name="inspector">The folder check of the quota.</param>
/// <param name="gate">The command gate, taken around the claim and around the record's write only.</param>
/// <param name="creations">The folders a create is working on.</param>
/// <param name="removals">The trees a remove is deleting.</param>
internal sealed class WorktreeCreateClaims(IWorktreeRegistry registry, IWorktreeTracking tracking, IWorktreeInspector inspector, ICommandGate gate, WorktreeCreations creations, WorktreeRemovals removals)
{
    private const int Rounds = 3;   // why: each round waits for one other create of the folder to end; after three waits and one more look the caller asks again
    private const int TrackTries = 3;   // why: the tree is made by then; three waits of 5 s for the gate, then the next create of the branch tracks it

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> _repos = new(StringComparer.Ordinal);   // why: one 'git worktree add' at a time in a repo, as it was under the gate; never removed, a profile names few repos

    /// <summary>What a create asks for: the repo, the folder and its id, who asks, and whether an idle tree may be re-pointed in place of a new one.</summary>
    /// <param name="Repo">The profile's repo name.</param>
    /// <param name="Path">The folder.</param>
    /// <param name="Ref">The folder's id.</param>
    /// <param name="Caller">Who asks.</param>
    /// <param name="Reuse">True for reuse-clean.</param>
    internal sealed record Ask(string Repo, string Path, string Ref, CallerContext Caller, bool Reuse);

    /// <summary>What the claim found: the record tracked for the folder, and why a new tree is one too many (only a reuse-clean gets this far over the quota: re-pointing an idle tree adds none).</summary>
    /// <param name="Held">The tracked record of the folder, or null.</param>
    /// <param name="OverQuota">SND-WT-005, or null.</param>
    internal sealed record Admitted(ManagedWorktree? Held, Error? OverQuota);

    /// <summary>Gets the token cancelled when the process stops.</summary>
    internal CancellationToken Stopping { get; } = gate.Stopping;

    /// <summary>
    /// Runs a git step that writes a checkout. It gets no token: neither a caller that leaves nor a stop of the process ends it, because a git killed in its checkout leaves a half-made tree (issue 6016).
    /// A stop only ends the wait, so the create is answered and git goes on by itself. None starts once the process is stopping.
    /// </summary>
    /// <param name="git">Starts the step.</param>
    /// <typeparam name="T">What the step answers.</typeparam>
    /// <returns>The step's answer; throws <see cref="OperationCanceledException"/> when the process stops first.</returns>
    internal Task<T> LetFinish<T>(Func<CancellationToken, ValueTask<T>> git)
    {
        Stopping.ThrowIfCancellationRequested();
        return git(CancellationToken.None).AsTask().WaitAsync(Stopping);
    }

    /// <summary>The turn of the repo's main checkout: whoever holds it runs 'git worktree add' there.</summary>
    /// <param name="repoRoot">The main checkout.</param>
    /// <returns>The lock; wait for it and release it.</returns>
    internal static SemaphoreSlim Turn(string repoRoot) => _repos.GetOrAdd(repoRoot, static _ => new SemaphoreSlim(1, 1));

    /// <summary>Step 1: claims the folder. On success the caller owns the claim and gives it back with <see cref="Release"/>.</summary>
    /// <param name="ask">What is asked for.</param>
    /// <param name="cancellationToken">Cancels the wait for the gate and for another create of the folder.</param>
    /// <returns>What was found, or the refusal: SND-AUTH-002, SND-WT-005, SND-WT-007, SND-WT-009 or SND-API-009.</returns>
    internal async ValueTask<Result<Admitted>> Admit(Ask ask, CancellationToken cancellationToken)
    {
        var id = WorktreeId.From(ask.Ref);
        for (var round = 0; round < Rounds; round++)
        {
            if (await Once(ask, id, cancellationToken).ConfigureAwait(false) is { } answer)
            {
                return answer;
            }

            await creations.Ended(id).WaitAsync(cancellationToken).ConfigureAwait(false);   // outside the gate: the other create's git takes as long as it takes
        }

        // the last wait is over too: one more look, so a tree that is ready by now is answered and not refused
        return await Once(ask, id, cancellationToken).ConfigureAwait(false) ?? WorktreeCreations.Busy(id, creations.Since(id) ?? default);
    }

    /// <summary>The tracked worktrees, for the reuse-clean scan.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records, or SND-WT-009.</returns>
    internal ValueTask<Result<IReadOnlyList<ManagedWorktree>>> Tracked(CancellationToken cancellationToken) => registry.ReadForWrite(cancellationToken);

    /// <summary>Since when a remove is deleting the tree.</summary>
    /// <param name="worktreeId">The tracked id.</param>
    /// <returns>The time, or null when none runs.</returns>
    internal DateTimeOffset? Removing(WorktreeId worktreeId) => removals.Since(worktreeId);

    /// <summary>Claims an idle tree for a reuse-clean, outside the gate: the claim is taken first and the remove's mark read after, as a remove does the other way round, so one of the two sees the other.</summary>
    /// <param name="idle">The tracked tree.</param>
    /// <returns>False when a create or a remove works on it; true when the caller owns the claim and gives it back with <see cref="Release"/>.</returns>
    internal bool TryTake(ManagedWorktree idle)
    {
        var id = WorktreeId.From(idle.Ref);
        if (!creations.TryBegin(id, idle.Repo, idle.Owner, idle.Path))
        {
            return false;
        }

        if (removals.Since(id) is null)
        {
            return true;
        }

        creations.End(id);
        return false;
    }

    /// <summary>Gives a claim back.</summary>
    /// <param name="reference">The folder's id.</param>
    internal void Release(string reference) => creations.End(WorktreeId.From(reference));

    /// <summary>Step 2: writes the record of a tree git made and tells the boards.</summary>
    /// <param name="record">The record.</param>
    /// <returns>Null when written; SND-WT-009, or SND-API-009 when the gate stayed busy or the process stops.</returns>
    internal async ValueTask<Error?> Track(ManagedWorktree record)
    {
        for (var attempt = 1; attempt <= TrackTries; attempt++)
        {
            using var held = await gate.Enter(CancellationToken.None).ConfigureAwait(false);
            if (held is null)
            {
                continue;
            }

            var added = await registry.Add(record, CancellationToken.None).ConfigureAwait(false);
            if (added.IsError)
            {
                return added.Error;
            }

            await tracking.Track(record, CancellationToken.None).ConfigureAwait(false);
            return null;
        }

        var reason = gate.Stopping.IsCancellationRequested ? "the process is stopping" : "other commands held the command gate";
        return SindriErrors.CommandBusy.With($"{record.Path} is made, but it is not tracked yet: {reason} (fix: sindri worktree create {record.Branch} --base {record.BaseCommit} tracks it as it is; without --base it is SND-WT-002 once main has moved)");
    }

    // under the gate; null when another create holds the folder (the caller waits for it outside the gate and asks again)
    private async ValueTask<Result<Admitted>?> Once(Ask ask, WorktreeId id, CancellationToken cancellationToken)
    {
        using var held = await gate.Enter(cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return SindriErrors.CommandBusy.With(gate.Stopping.IsCancellationRequested
                ? "the process is stopping; no worktree was made: create it again after the next start"
                : "another command held the command gate for 5 s; no worktree was made: try again in a moment");
        }

        if (removals.Since(id) is { } removing)
        {
            return WorktreeRemovals.Busy(id, removing);
        }

        if (creations.Since(id) is not null)
        {
            return null;
        }

        var tracked = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (tracked.IsError)
        {
            return tracked.Error;
        }

        var decided = Decide(ask, tracked.Value);
        return decided.IsError || creations.TryBegin(id, ask.Repo, ask.Caller.Actor, ask.Path) ? decided : null;   // why: a reuse-clean claims its idle tree outside the gate, so the folder may be taken since the look above
    }

    private Result<Admitted> Decide(Ask ask, IReadOnlyList<ManagedWorktree> tracked)
    {
        var held = tracked.FirstOrDefault(w => string.Equals(w.Ref, ask.Ref, StringComparison.Ordinal));
        if (held is not null && ask.Caller.Class == CallerClass.Session && !string.Equals(held.Owner, ask.Caller.Actor, StringComparison.Ordinal))
        {
            return SindriErrors.AuthRefused.With($"{held.Ref} was made by {held.Owner}");
        }

        var over = Quota(tracked, held, ask);
        if (over is not null && (held is not null || !ask.Reuse))
        {
            return over;
        }

        return new Admitted(held, over);
    }

    /// <summary>
    /// Why one more tree is too many, or null. Only a record whose folder is there counts: a tree that 'git worktree remove' took away keeps its record until a sweep or a remove. So a tree the caller already
    /// holds needs no room while its folder is there, and needs it again once the folder is gone. A folder a create is making counts too, tracked or not: its git runs outside the gate, and the
    /// creates that are let in meanwhile must not add up to more than the cap.
    /// </summary>
    private Error? Quota(IReadOnlyList<ManagedWorktree> tracked, ManagedWorktree? held, Ask ask)
    {
        if (held is not null && inspector.FolderExists(held.Path))
        {
            return null;
        }

        if (Folders(tracked.Where(w => string.Equals(w.Repo, ask.Repo, StringComparison.Ordinal)), creations.PathsIn(ask.Repo)) >= WorktreeNames.PerRepoCap)
        {
            return SindriErrors.WorktreeQuota.With($"{ask.Repo} already holds {WorktreeNames.PerRepoCap} tracked worktrees (fix: sindri worktree sweep, or remove one)");
        }

        return ask.Caller.Class == CallerClass.Session && Folders(tracked.Where(w => string.Equals(w.Owner, ask.Caller.Actor, StringComparison.Ordinal)), creations.PathsOf(ask.Caller.Actor)) >= WorktreeNames.PerSessionCap
            ? SindriErrors.WorktreeQuota.With($"this session already holds {WorktreeNames.PerSessionCap} worktrees (fix: worktree_release one)")
            : null;
    }

    // the folders that are there, and the ones being made: a folder that is both counts once
    private int Folders(IEnumerable<ManagedWorktree> tracked, IReadOnlyList<string> making) =>
        tracked.Select(static w => w.Path).Where(inspector.FolderExists).Union(making, StringComparer.Ordinal).Count();
}
