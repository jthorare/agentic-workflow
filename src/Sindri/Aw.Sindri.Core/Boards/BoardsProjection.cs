using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Folds the board, session-link and worktree events into the views.db 0018 views (boards spec, D13, D14): a pure fold a 'views rebuild' reproduces. An event for a
/// worktree the view doesn't hold is skipped. The cards and their history are <see cref="BoardCardsProjection"/>'s. Nothing here reads Context: the open-PR radar and the
/// PR-only cards are composed at read time.
/// </summary>
/// <param name="events">Reads the payloads through the package's AwJson options.</param>
internal sealed class BoardsProjection(EventFactory events) : IProjection
{
    private static readonly HashSet<string> _types =
    [
        EventTypes.BoardCreated, EventTypes.BoardSettingsUpdated, EventTypes.BoardLayoutUpdated, EventTypes.BoardArchived, EventTypes.BoardBindingSaved, EventTypes.BoardColumnRuleSaved, EventTypes.BoardBindingStateSet,
        EventTypes.BoardPrClosed, EventTypes.BoardAssigneeSet, EventTypes.BoardAssigneeSynced, EventTypes.SessionLinked, EventTypes.SessionUnlinked, EventTypes.WorktreeTracked, EventTypes.WorktreePrBound, EventTypes.WorktreeReleased,
    ];

    public IReadOnlyList<string> Views => [ViewNames.Boards, ViewNames.BoardBindings, ViewNames.SessionLinks, ViewNames.Worktrees];

    public bool Handles(string eventType) => _types.Contains(eventType);

    public ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(rows);
        var at = recorded.Envelope.OccurredAt;
        return recorded.Envelope.Type switch
        {
            EventTypes.BoardCreated => Put<BoardCreated, BoardRow>(recorded, rows, ViewNames.Boards, p => (p.Board.Value, new BoardRow(p.Board, p.Name, p.Columns, p.Repo, at, AutoMove: false, ProjectKey: p.ProjectKey, Assignee: p.Assignee)), cancellationToken),
            EventTypes.BoardAssigneeSet => Edit<BoardAssigneeSet, BoardRow>(recorded, rows, static p => (ViewNames.Boards, p.Board.Value), static (b, p) => b with { Assignee = p.Assignee }, cancellationToken),
            EventTypes.BoardAssigneeSynced => Edit<BoardAssigneeSynced, BoardRow>(recorded, rows, static p => (ViewNames.Boards, p.Board.Value), (b, p) => b with { Members = p.Members, Snapshot = p.Snapshot, SyncedAt = at }, cancellationToken),
            EventTypes.BoardSettingsUpdated => Edit<BoardSettingsUpdated, BoardRow>(recorded, rows, static p => (ViewNames.Boards, p.Board.Value), static (b, p) => b with { AutoMove = p.AutoMove }, cancellationToken),
            EventTypes.BoardLayoutUpdated => Layout(recorded, rows, cancellationToken),
            EventTypes.BoardArchived => Edit<BoardArchived, BoardRow>(recorded, rows, static p => (ViewNames.Boards, p.Board.Value), static (b, p) => b with { Archived = p.Archived }, cancellationToken),
            EventTypes.BoardBindingSaved or EventTypes.BoardColumnRuleSaved => SavedBinding(recorded, rows, at, cancellationToken),
            EventTypes.BoardBindingStateSet => Edit<BoardBindingStateSet, BoardBindingRow>(recorded, rows, static p => (ViewNames.BoardBindings, p.Id.Value), (b, p) => b with { Paused = p.Paused, Disabled = p.Disabled, Revision = Math.Max(b.Revision, p.Revision), UpdatedAt = at }, cancellationToken),
            EventTypes.SessionLinked => Put<SessionLinked, SessionLinkRow>(recorded, rows, ViewNames.SessionLinks,
                p => (p.Session.Value, new SessionLinkRow(p.Session, p.ProjectId, p.IssueKey, p.PrimaryPr, p.Card, at)), cancellationToken),
            EventTypes.SessionUnlinked => Delete<SessionUnlinked>(recorded, rows, static p => (ViewNames.SessionLinks, p.Session.Value), cancellationToken),
            EventTypes.WorktreeTracked => Put<WorktreeTracked, WorktreeRow>(recorded, rows, ViewNames.Worktrees,
                p => (p.Worktree.Value, new WorktreeRow(p.Worktree, p.Repo, p.Path, p.Branch, p.Session, p.Card, p.PrimaryPr, Reclaimable: false, at)), cancellationToken),
            // why: a worktree bound to another PR is live work again, so it stops being reclaimable
            EventTypes.WorktreePrBound => Edit<WorktreePrBound, WorktreeRow>(recorded, rows, static p => Worktree(p.Worktree), static (w, p) => w with { PrimaryPr = p.PrimaryPr, Reclaimable = false }, cancellationToken),
            EventTypes.WorktreeReleased => Delete<WorktreeReleased>(recorded, rows, static p => Worktree(p.Worktree), cancellationToken),
            EventTypes.BoardPrClosed => Closed(recorded, rows, cancellationToken),
            _ => ValueTask.FromResult<Result<Unit>>(Unit.Value),
        };
    }

    // why: rules name their column, so a renamed one takes them with it; their revision stays, so a run in flight still moves its card
    private async ValueTask<Result<Unit>> Layout(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var edited = await Edit<BoardLayoutUpdated, BoardRow>(recorded, rows, static p => (ViewNames.Boards, p.Board.Value), static (b, p) => WithLayout(b, p), cancellationToken).ConfigureAwait(false);
        var payload = events.Payload<BoardLayoutUpdated>(recorded);
        if (edited.IsError || payload.IsError || payload.Value.Column is not { } rename)
        {
            return edited;
        }

        var held = await rows.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, payload.Value.Board.Value, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        foreach (var rule in held.Value)
        {
            var renamed = rule with { Column = rename.Apply(rule.Column)!, OutcomeDestination = rename.Apply(rule.OutcomeDestination) };
            var put = await rows.Put(ViewNames.BoardBindings, rule.Id.Value, renamed, cancellationToken).ConfigureAwait(false);
            if (put.IsError)
            {
                return put.Error;
            }
        }

        return Unit.Value;
    }

    private static BoardRow WithLayout(BoardRow board, BoardLayoutUpdated written)
    {
        var after = board with { Name = written.Name ?? board.Name, Icon = written.SetIcon ? written.Icon : board.Icon };
        return written.Column is not { } rename
            ? after
            : after with { Columns = [.. board.Columns.Select(c => rename.Apply(c)!)], ColumnsRevision = board.ColumnsRevision + 1 };
    }

    private static (string View, string Key) Worktree(WorktreeId worktree) => (ViewNames.Worktrees, worktree.Value);

    private async ValueTask<Result<Unit>> SavedBinding(LedgerEvent recorded, IViewRows rows, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var saved = events.Payload<BoardBindingSaved>(recorded);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var p = saved.Value;
        var prior = await rows.Get<BoardBindingRow>(ViewNames.BoardBindings, p.Id.Value, cancellationToken).ConfigureAwait(false);
        if (prior.IsError)
        {
            return prior.Error;
        }

        var row = new BoardBindingRow(
            p.Id, p.Board, p.Column, p.Event, p.ActionName, p.Filter, p.Workflow, p.WorkflowRevision, p.SpecHash, p.Repo, p.InputMap, p.OutcomeDestination,
            Paused: prior.Value?.Paused ?? false,
            Disabled: prior.Value?.Disabled ?? false,
            Revision: Math.Max(prior.Value?.Revision ?? 0, p.Revision),
            UpdatedAt: at)
        {
            Skills = p.Skills,
        };
        return await rows.Put(ViewNames.BoardBindings, p.Id.Value, row, cancellationToken).ConfigureAwait(false);
    }

    // the named worktrees turn reclaimable; one the view no longer holds is skipped
    private async ValueTask<Result<Unit>> Closed(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var closed = events.Payload<BoardPrClosed>(recorded);
        if (closed.IsError)
        {
            return closed.Error;
        }

        foreach (var id in closed.Value.Worktrees)
        {
            var held = await rows.Get<WorktreeRow>(ViewNames.Worktrees, id.Value, cancellationToken).ConfigureAwait(false);
            if (held.IsError)
            {
                return held.Error;
            }

            if (held.Value is { } row)
            {
                var put = await rows.Put(ViewNames.Worktrees, id.Value, row with { Reclaimable = true }, cancellationToken).ConfigureAwait(false);
                if (put.IsError)
                {
                    return put.Error;
                }
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> Put<TPayload, TRow>(LedgerEvent recorded, IViewRows rows, string view, Func<TPayload, (string Key, TRow Row)> row, CancellationToken cancellationToken)
        where TRow : class
    {
        var payload = events.Payload<TPayload>(recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var (key, value) = row(payload.Value);
        return await rows.Put(view, key, value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Edit<TPayload, TRow>(LedgerEvent recorded, IViewRows rows, Func<TPayload, (string View, string Key)> target, Func<TRow, TPayload, TRow> fold, CancellationToken cancellationToken)
        where TRow : class
    {
        var payload = events.Payload<TPayload>(recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var (view, key) = target(payload.Value);
        var held = await rows.Get<TRow>(view, key, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        return held.Value is null ? Unit.Value : await rows.Put(view, key, fold(held.Value, payload.Value), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Delete<TPayload>(LedgerEvent recorded, IViewRows rows, Func<TPayload, (string View, string Key)> target, CancellationToken cancellationToken)
    {
        var payload = events.Payload<TPayload>(recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var (view, key) = target(payload.Value);
        return await rows.Delete(view, key, cancellationToken).ConfigureAwait(false);
    }
}
