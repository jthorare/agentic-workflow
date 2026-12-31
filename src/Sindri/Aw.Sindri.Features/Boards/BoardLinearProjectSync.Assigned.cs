using System.Collections.Concurrent;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The assigned-to-me source: one complete read of the connected user's open issues, the cards written through the same gate as project sync, then one
/// 'board.assignee.synced' that publishes which cards are on the board. A failed or partial run publishes nothing, so the last members stay; a card that drops
/// out keeps its row, links and history, and shows again when the issue comes back. Nothing here writes to Linear.
/// </summary>
internal sealed partial class BoardLinearProjectSync
{
    /// <summary>The source word of an assigned-to-me sync.</summary>
    internal const string AssignedSource = "assignedToMe";

    // why: one refresh of a board at a time, so an older read can't publish over a newer one
    private static readonly ConcurrentDictionary<BoardId, SemaphoreSlim> _refreshing = new();

    /// <summary>Who the profile's Linear key belongs to, for binding a board.</summary>
    internal async ValueTask<Result<BoardAssignee>> Connected(CancellationToken cancellationToken)
    {
        var read = await ReadAssigned(cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : new BoardAssignee(read.Value.Workspace.Value, read.Value.Viewer.Value, read.Value.WorkspaceKey);
    }

    private async ValueTask<Result<LinearAssignmentSet>> ReadAssigned(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var parsed = SettingsReader.Read(approved.Value?.Profile.Context);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        return assigned?.Assignments is not { } source || parsed.Value.Linear is not { } settings
            ? SindriErrors.InvalidInput.With("Linear isn't connected in the profile (context.sources.linear)")
            : await source.Open(settings, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SyncBoardLinearResponse>> SyncAssigned(BoardId id, CancellationToken cancellationToken)
    {
        var gateway = _refreshing.GetOrAdd(id, static _ => new SemaphoreSlim(1, 1));
        await gateway.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SyncAssignedLocked(id, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = gateway.Release();
        }
    }

    private async ValueTask<Result<SyncBoardLinearResponse>> SyncAssignedLocked(BoardId id, CancellationToken cancellationToken)
    {
        var board = await FreshBoard(id, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var assignee = board.Value.Assignee!;   // why: FreshBoard answers only a board with an assignee
        var read = await ReadAssigned(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (!string.Equals(read.Value.Workspace.Value, assignee.Workspace, StringComparison.Ordinal) || !string.Equals(read.Value.Viewer.Value, assignee.Viewer, StringComparison.Ordinal))
        {
            return SindriErrors.InvalidInput.With("the connected Linear account isn't the one this board follows; reconnect that account, then sync again. The board is unchanged");
        }

        var existing = await ExistingCards(id, cancellationToken).ConfigureAwait(false);
        if (existing.IsError)
        {
            return existing.Error;
        }

        var target = new SyncTarget(board.Value, AssignedSource, existing.Value, read.Value.WorkspaceKey);
        var applied = await ApplyAssigned(target, read.Value.Issues, cancellationToken).ConfigureAwait(false);
        return applied.IsError
            ? applied.Error
            : await Publish(id, assignee, applied.Value.Members, applied.Value.Counts, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(List<string> Members, Counts Counts)>> ApplyAssigned(SyncTarget target, IReadOnlyList<LinearAssignedIssue> issues, CancellationToken cancellationToken)
    {
        var (byIssue, byKey) = Held(target);
        var members = new List<string>(issues.Count);
        var counts = new Counts();
        foreach (var issue in issues)
        {
            if (BoardCardIds.Linear(issue.Id.Value, target.Workspace) is not { } source
                || BoardLinearColumnMap.MapOpen(issue.StateName, issue.StateType, target.Board.Columns) is not { } column)
            {
                return SindriErrors.InvalidInput.With($"Linear issue {SafeText.Line(SafeText.Escape(issue.Identifier), 40)} has no usable id or the board has no column; the board is unchanged");
            }

            var derived = BoardCardIds.For(target.Board.Id, source);
            var card = byIssue.TryGetValue(source.Identity, out var same) ? same.Find(c => c.Id == derived) ?? same[0] : byKey.GetValueOrDefault(issue.Identifier);
            var outcome = await SyncAssignedIssue(card, derived, Wanted(target.Board.Id, source, new IssueText(issue.Title, issue.Identifier, issue.Id.Value), column) with { Synced = true }, column, cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                return outcome.Error;
            }

            counts.Record(outcome.Value);
            members.Add((card?.Id ?? derived).Value);
        }

        members.Sort(StringComparer.Ordinal);
        return (members, counts);
    }

    private static (Dictionary<string, List<BoardCardRow>> ByIssue, Dictionary<string, BoardCardRow> ByKey) Held(SyncTarget target)
    {
        // why: matched by the issue's uuid, so a card added by hand keeps its links, even one whose id predates the derived ids
        var byIssue = target.Existing.Values
            .Where(static c => c.Source?.Kind == BoardCardSource.Linear)
            .GroupBy(static c => c.Source!.Identity, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static g => g.Key, static g => g.OrderBy(static c => c.Archived).ThenBy(static c => c.UpdatedAt).ThenBy(static c => c.Id.Value, StringComparer.Ordinal).ToList(), StringComparer.OrdinalIgnoreCase);
        // why: a manual or agent-bound card for the same issue key is that issue's card; a second one is never added
        var byKey = target.Existing.Values
            .Where(static c => c.Source?.Kind != BoardCardSource.Linear && c.IssueKey is not null)
            .GroupBy(static c => c.IssueKey!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static g => g.Key, static g => g.OrderBy(static c => c.Archived).ThenByDescending(static c => c.UpdatedAt).ThenBy(static c => c.Id.Value, StringComparer.Ordinal).First(), StringComparer.OrdinalIgnoreCase);
        return (byIssue, byKey);
    }

    private async ValueTask<Result<IssueOutcome>> SyncAssignedIssue(BoardCardRow? card, BoardCardId derived, BoardCardUpsert upsert, string column, CancellationToken cancellationToken)
    {
        if (card is null)
        {
            return await AddNew(upsert, cancellationToken).ConfigureAwait(false);
        }

        if (card.HandsOff || card.Archived || card.Id != derived)
        {
            return IssueOutcome.Skip();
        }

        return await UpdateExisting(card.Id, upsert, column, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SyncBoardLinearResponse>> Publish(BoardId id, BoardAssignee assignee, List<string> members, Counts counts, CancellationToken cancellationToken)
    {
        // why: the board may have been archived while Linear was read
        var board = await FreshBoard(id, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value.Assignee != assignee)
        {
            return board.IsError ? board.Error : SindriErrors.InvalidInput.With("the board changed while syncing; sync again");
        }

        var before = board.Value.Members ?? [];
        var removed = before.Count(m => !members.Contains(m, StringComparer.Ordinal));
        var sequence = counts.MaxSequence;
        if (board.Value.SyncedAt is null || removed > 0 || members.Count != before.Count)
        {
            var published = await assigned!.Writer!.Record(   // why: an assigned board is only bound when the sources are wired
                new BoardAssigneeSynced(id, members, board.Value.Snapshot + 1), cancellationToken).ConfigureAwait(false);
            if (published.IsError)
            {
                return published.Error;
            }

            sequence = Max(sequence, published.Value);
        }

        return new SyncBoardLinearResponse(id, ProjectKey: null, counts.Added, counts.Updated, counts.Skipped, members.Count, sequence, AssignedSource, removed);
    }

    private async ValueTask<Result<BoardRow>> FreshBoard(BoardId id, CancellationToken cancellationToken)
    {
        if (assigned is { Progress: { } progress, Ledger: { } ledger })
        {
            var ready = await ViewsReady.Wait(progress, ledger, "the board wasn't synced", cancellationToken).ConfigureAwait(false);
            if (ready.IsError)
            {
                return ready.Error;
            }
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        return board.Value is { Archived: false, Assignee: not null } row ? row : SindriErrors.BoardNotFound.With($"No board {id.Value} (sindri board list shows them)");
    }
}
