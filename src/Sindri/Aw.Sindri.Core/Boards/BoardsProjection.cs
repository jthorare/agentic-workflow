using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Folds the board, session-link and worktree events into the views.db 0018 views (boards spec, D13, D14): a pure fold a 'views rebuild' reproduces. An event for a card or
/// worktree the view doesn't hold is skipped. Nothing here reads Context: the open-PR radar and the PR-only cards are composed at read time.
/// </summary>
/// <param name="events">Reads the payloads through the package's AwJson options.</param>
internal sealed class BoardsProjection(EventFactory events) : IProjection
{
    private static readonly HashSet<string> _types =
    [
        EventTypes.BoardCreated, EventTypes.BoardCardAdded, EventTypes.BoardCardMoved, EventTypes.BoardCardPrBound, EventTypes.BoardCardFlagsSet, EventTypes.BoardCardRemoved,
        EventTypes.BoardPrClosed, EventTypes.SessionLinked, EventTypes.SessionUnlinked, EventTypes.WorktreeTracked, EventTypes.WorktreePrBound, EventTypes.WorktreeReleased,
    ];

    public IReadOnlyList<string> Views => [ViewNames.Boards, ViewNames.BoardCards, ViewNames.SessionLinks, ViewNames.Worktrees];

    public bool Handles(string eventType) => _types.Contains(eventType);

    public ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(rows);
        var at = recorded.Envelope.OccurredAt;
        return recorded.Envelope.Type switch
        {
            EventTypes.BoardCreated => Put<BoardCreated, BoardRow>(recorded, rows, ViewNames.Boards, p => (p.Board.Value, new BoardRow(p.Board, p.Name, p.Columns, p.Repo, at)), cancellationToken),
            EventTypes.BoardCardAdded => Put<BoardCardAdded, BoardCardRow>(recorded, rows, ViewNames.BoardCards,
                p => (p.Card.Value, new BoardCardRow(p.Card, p.Board, p.Column, p.Title, p.IssueKey, p.PrimaryPr, HandsOff: false, Version: 1, at)), cancellationToken),
            EventTypes.BoardCardMoved => Edit<BoardCardMoved, BoardCardRow>(recorded, rows, static p => Card(p.Card), (c, p) => c with { Column = p.Column, Version = p.Version, UpdatedAt = at }, cancellationToken),
            EventTypes.BoardCardPrBound => Edit<BoardCardPrBound, BoardCardRow>(recorded, rows, static p => Card(p.Card), (c, p) => c with { PrimaryPr = p.PrimaryPr, Version = p.Version, UpdatedAt = at }, cancellationToken),
            EventTypes.BoardCardFlagsSet => Edit<BoardCardFlagsSet, BoardCardRow>(recorded, rows, static p => Card(p.Card), (c, p) => c with { HandsOff = p.HandsOff, Version = p.Version, UpdatedAt = at }, cancellationToken),
            EventTypes.BoardCardRemoved => Delete<BoardCardRemoved>(recorded, rows, static p => Card(p.Card), cancellationToken),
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

    private static (string View, string Key) Card(BoardCardId card) => (ViewNames.BoardCards, card.Value);

    private static (string View, string Key) Worktree(WorktreeId worktree) => (ViewNames.Worktrees, worktree.Value);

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
