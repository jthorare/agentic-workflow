using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Folds the 'board.card.*' events into the cards (views.db 0018) and each card's history (views.db 0019, issue 5247): a pure fold a 'views rebuild' reproduces. A history line
/// is keyed by its event's sequence, so folding an event twice writes the same line. An event for a card the view doesn't hold is skipped. An event recorded before sources,
/// links and reopens existed folds as it always did, and gets its history line too. A link whose target another card holds folds as a conflict on the asking card
/// (<see cref="BoardCardRules.Holder"/>), whatever the writer saw when it recorded it: two cards never share work silently. A card's version never goes back: an event whose writer
/// read an older version (another writer's event came between) keeps the version the card has, so the next 'v&lt;version&gt;' key is always a new one.
/// </summary>
/// <param name="events">Reads the payloads through the package's AwJson options.</param>
internal sealed partial class BoardCardsProjection(EventFactory events) : IProjection
{
    private static readonly HashSet<string> _types =
    [
        EventTypes.BoardCardAdded, EventTypes.BoardCardUpdated, EventTypes.BoardCardMoved, EventTypes.BoardCardPrBound, EventTypes.BoardCardFlagsSet, EventTypes.BoardCardRemoved, EventTypes.BoardCardDetailsSet,
        EventTypes.BoardCardArchiveSet, EventTypes.BoardCardLinked, EventTypes.BoardCardLinkConflicted, EventTypes.BoardCardReopened, EventTypes.BoardCardMerged, EventTypes.BoardCardMergeUnanswered, EventTypes.BoardBindingSettled,
        EventTypes.BoardCardReplied, EventTypes.BoardColumnStarted, EventTypes.BoardColumnReported, EventTypes.BoardPrObserved, EventTypes.BoardCardProofRecorded,
    ];

    public IReadOnlyList<string> Views => [ViewNames.BoardCards, ViewNames.BoardCardHistory, ViewNames.BoardCardReplies];

    public bool Handles(string eventType) => _types.Contains(eventType);

    public ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(rows);
        var fold = new Fold(recorded, rows, cancellationToken);
        return recorded.Envelope.Type switch
        {
            EventTypes.BoardCardAdded => Added(fold),
            EventTypes.BoardCardPrBound => PrBound(fold),
            EventTypes.BoardCardLinked => Linked(fold),
            EventTypes.BoardCardLinkConflicted => Conflicted(fold),
            EventTypes.BoardCardReplied => Replied(fold),
            EventTypes.BoardCardRemoved => Removed(fold),
            EventTypes.BoardBindingSettled => Settled(fold),
            EventTypes.BoardColumnStarted => ColumnStarted(fold),
            EventTypes.BoardColumnReported => ColumnReported(fold),
            EventTypes.BoardPrObserved => Observed(fold),
            _ => Field(fold),
        };
    }

    private async ValueTask<Result<Unit>> Replied(Fold fold)
    {
        var payload = events.Payload<BoardCardReplied>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var card = await fold.Card(p.Card).ConfigureAwait(false);
        if (card.IsError || card.Value is null)
        {
            return card.IsError ? card.Error : Unit.Value;
        }

        var row = new BoardCardReplyRow(p.Card, p.ReplyId, p.Caller, p.Launch, p.Route, p.Target, fold.Recorded.Sequence, fold.At, p.Text);
        return await fold.Rows.Put(ViewNames.BoardCardReplies, BoardCardHistoryRow.Key(p.Card, row.Sequence), row, fold.Cancellation).ConfigureAwait(false);
    }

    // the events that change the card's own fields: title and key, column, hands-off, and a reopen
    private ValueTask<Result<Unit>> Field(Fold fold)
    {
        var at = fold.At;
        return fold.Recorded.Envelope.Type switch
        {
            EventTypes.BoardCardProofRecorded => Change<BoardCardProofRecorded>(fold, static p => p.Card,
                (c, p) => (c with { ProofSummary = BoardCardProofSummary.From(p, at), UpdatedAt = at }, fold.Line(c, BoardCardChange.ProofRecorded))),
            EventTypes.BoardCardArchiveSet => Change<BoardCardArchiveSet>(fold, static p => p.Card,
                (c, p) => (c with { Archived = p.Archived, Removed = p.Archived, HandsOff = c.HandsOff || p.Hold is not null, Version = p.Version, UpdatedAt = at, AutoMove = null },
                    fold.Line(c, p.Archived ? BoardCardChange.Removed : BoardCardChange.Restored) with { Reason = p.Hold })),
            EventTypes.BoardCardUpdated => Change<BoardCardUpdated>(fold, static p => p.Card,
                (c, p) => (c with { Title = p.Title, IssueKey = p.IssueKey, Version = p.Version, UpdatedAt = at }, fold.Line(c, BoardCardChange.Updated) with { Title = p.Title, IssueKey = p.IssueKey })),
            EventTypes.BoardCardMoved => Change<BoardCardMoved>(fold, static p => p.Card,
                (c, p) => (c with { Column = p.Column, ProofSummary = c.ProofSummary?.Moved(Done(c.Column), Done(p.Column), c.PrimaryPr is not null), Version = p.Version, UpdatedAt = at, Archived = p.Archived, AutoMove = null }, fold.Line(c, BoardCardChange.Moved) with { Column = p.Column, From = p.Run is { } run ? "run:" + run.Value : null })),
            EventTypes.BoardCardDetailsSet => Change<BoardCardDetailsSet>(fold, static p => p.Card,
                (c, p) => (c with { Notes = Field(p.Notes, c.Notes), Priority = Field(p.Priority, c.Priority), Due = Field(p.Due, c.Due), Labels = Field(p.Labels, c.Labels), Agent = Field(p.Agent, c.Agent), UpdatedAt = at }, fold.Line(c, BoardCardChange.Updated))),
            EventTypes.BoardCardFlagsSet => Change<BoardCardFlagsSet>(fold, static p => p.Card,
                (c, p) => (c with { HandsOff = p.HandsOff, Version = p.Version, UpdatedAt = at, AutoMove = null }, fold.Line(c, BoardCardChange.HandsOff) with { HandsOff = p.HandsOff, Reason = p.Reason })),
            EventTypes.BoardCardReopened => Change<BoardCardReopened>(fold, static p => p.Card,
                (c, p) => (c with { Column = p.Column, Version = p.Version, UpdatedAt = at, Archived = false, AutoMove = null, ProofSummary = c.ProofSummary?.Reopened(), Reopened = new BoardCardReopen(p.Reason, p.RevertPr, at) },
                    fold.Line(c, BoardCardChange.Reopened) with { Column = p.Column, Reason = p.Reason, Target = PrTarget(p.RevertPr) })),
            // why: an 'updated' line, so the history's rows and the view version stay as they are
            EventTypes.BoardCardMerged => Change<BoardCardMerged>(fold, static p => p.Card,
                (c, p) => (c with { ProofSummary = c.ProofSummary?.Merged(p.Head) }, fold.Line(c, BoardCardChange.Updated) with { Reason = $"merged {MergedAt(p.Pr, p.Head)}{(p.WithoutReview ? " without a review" : string.Empty)}", Target = PrTarget(p.Pr) })),
            EventTypes.BoardCardMergeUnanswered => Change<BoardCardMergeUnanswered>(fold, static p => p.Card,
                (c, p) => (c, fold.Line(c, BoardCardChange.Updated) with { Reason = $"Merge asked for; GitHub gave no answer ({MergedAt(p.Pr, p.Head)}{(p.WithoutReview ? ", without a review" : string.Empty)})", Target = PrTarget(p.Pr) })),
            _ => ValueTask.FromResult<Result<Unit>>(Unit.Value),
        };
    }

    // null keeps what the card has, an empty text clears it
    private static string? Field(string? sent, string? kept) => sent is null ? kept : sent.Length == 0 ? null : sent;

    private static bool Done(string column) => string.Equals(column, "Done", StringComparison.OrdinalIgnoreCase);

    private static string MergedAt(string pr, string head) => $"{pr} at {head[..Math.Min(7, head.Length)]}";

    private static string? PrTarget(string? pr) => pr is null ? null : BoardCardTarget.OfPr(pr);

    private async ValueTask<Result<Unit>> Added(Fold fold)
    {
        var payload = events.Payload<BoardCardAdded>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var card = new BoardCardRow(p.Card, p.Board, p.Column, p.Title, p.IssueKey, p.PrimaryPr, HandsOff: false, Version: 1, fold.At, p.Source);
        var line = fold.Line(card, BoardCardChange.Added) with { Title = p.Title, IssueKey = p.IssueKey, Column = p.Column, Target = PrTarget(p.PrimaryPr) };
        return await fold.Put(card, line).ConfigureAwait(false);
    }

    // a change of the card's own fields: the row and one history line
    private async ValueTask<Result<Unit>> Change<TPayload>(Fold fold, Func<TPayload, BoardCardId> target, Func<BoardCardRow, TPayload, (BoardCardRow Card, BoardCardHistoryRow Line)> change)
    {
        var payload = events.Payload<TPayload>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var held = await fold.Card(target(payload.Value)).ConfigureAwait(false);
        if (held.IsError || held.Value is null)
        {
            return held.IsError ? held.Error : Unit.Value;
        }

        var (card, line) = change(held.Value, payload.Value);
        return await fold.Put(card with { Version = Math.Max(held.Value.Version, card.Version) }, line).ConfigureAwait(false);
    }

    // Auto-move left the card where it is: the reason shows on the card and stays as a line of its history; a decision nobody waits for (it moved, Auto-move is off) changes nothing here
    private async ValueTask<Result<Unit>> Settled(Fold fold)
    {
        var payload = events.Payload<BoardBindingSettled>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        if (string.Equals(p.Reason, BoardAutoMoveReasons.MainRedCleared, StringComparison.Ordinal))
        {
            return await ForgetStaleWait(fold, p.Card).ConfigureAwait(false);
        }

        if (p.Moved || BoardAutoMoveReasons.Text(p.Reason, p.Column, p.Detail) is not { } text)
        {
            return Unit.Value;
        }

        var held = await fold.Card(p.Card).ConfigureAwait(false);
        if (held.IsError || held.Value is not { } card)
        {
            return held.IsError ? held.Error : Unit.Value;
        }

        var target = p.Run is { } run ? BoardCardTarget.Of(BoardCardLinkKind.Run, run.Value) : null;
        return await fold.Put(card with { AutoMove = new BoardCardAutoMove(p.Reason, text, fold.At, p.Run) }, fold.Line(card, BoardCardChange.AutoMove) with { Target = target, Reason = text }).ConfigureAwait(false);
    }

    // why: green checks leave nothing to wait for, and no run asks about a green commit
    private async ValueTask<Result<Unit>> Observed(Fold fold)
    {
        var payload = events.Payload<BoardPrObserved>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var merged = p.HeadSha is not null && string.Equals(p.Kind, "merged", StringComparison.Ordinal);
        if (!merged && !Green(p))
        {
            return Unit.Value;
        }

        var cards = await fold.Rows.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.PrimaryPr, BoardPr.Format(p.Repo, p.Number), fold.Cancellation).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        foreach (var card in cards.Value)
        {
            var forgot = merged
                ? await Merged(fold, card, p.HeadSha).ConfigureAwait(false)
                : await ForgetBaseLine(fold, card).ConfigureAwait(false);
            if (forgot.IsError)
            {
                return forgot.Error;
            }
        }

        return Unit.Value;
    }

    private static bool Green(BoardPrObserved p) =>
        string.Equals(p.Kind, "checks", StringComparison.Ordinal) && string.Equals(p.Outcome, "green", StringComparison.Ordinal);

    private static ValueTask<Result<Unit>> Merged(Fold fold, BoardCardRow card, string? head)
    {
        var summary = card.ProofSummary?.Merged(head);
        return summary == card.ProofSummary ? ValueTask.FromResult<Result<Unit>>(Unit.Value)
            : fold.Rows.Put(ViewNames.BoardCards, card.Id.Value, card with { ProofSummary = summary }, fold.Cancellation);
    }

    private static async ValueTask<Result<Unit>> ForgetStaleWait(Fold fold, BoardCardId id)
    {
        var card = await fold.Card(id).ConfigureAwait(false);
        return card.IsError ? card.Error : card.Value is { } held ? await ForgetBaseLine(fold, held).ConfigureAwait(false) : Unit.Value;
    }

    private static async ValueTask<Result<Unit>> ForgetBaseLine(Fold fold, BoardCardRow card) =>
        AboutTheBase(card.AutoMove?.Reason)
            ? await fold.Rows.Put(ViewNames.BoardCards, card.Id.Value, card with { AutoMove = null }, fold.Cancellation).ConfigureAwait(false)
            : Unit.Value;

    private static bool AboutTheBase(string? reason) =>
        string.Equals(reason, BoardAutoMoveReasons.MainRed, StringComparison.Ordinal)
        || string.Equals(reason, BoardAutoMoveReasons.MainRedOver, StringComparison.Ordinal)
        || string.Equals(reason, BoardAutoMoveReasons.MainRedGaveUp, StringComparison.Ordinal);

    // the card goes, and its history with it, so what it held is free again
    private async ValueTask<Result<Unit>> Removed(Fold fold)
    {
        var payload = events.Payload<BoardCardRemoved>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var card = payload.Value.Card;
        var lines = await fold.Rows.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Value, fold.Cancellation).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        foreach (var line in lines.Value)
        {
            var gone = await fold.Rows.Delete(ViewNames.BoardCardHistory, BoardCardHistoryRow.Key(card, line.Sequence), fold.Cancellation).ConfigureAwait(false);
            if (gone.IsError)
            {
                return gone.Error;
            }
        }

        var replies = await fold.Rows.Where<BoardCardReplyRow>(ViewNames.BoardCardReplies, ViewColumn.Card, card.Value, fold.Cancellation).ConfigureAwait(false);
        if (replies.IsError)
        {
            return replies.Error;
        }

        foreach (var line in replies.Value)
        {
            var gone = await fold.Rows.Delete(ViewNames.BoardCardReplies, BoardCardHistoryRow.Key(card, line.Sequence), fold.Cancellation).ConfigureAwait(false);
            if (gone.IsError)
            {
                return gone.Error;
            }
        }

        return await fold.Rows.Delete(ViewNames.BoardCards, card.Value, fold.Cancellation).ConfigureAwait(false);
    }

    /// <summary>One event being folded: the event, the rows of the open page and what the card reads and writes share.</summary>
    private readonly record struct Fold(LedgerEvent Recorded, IViewRows Rows, CancellationToken Cancellation)
    {
        public DateTimeOffset At => Recorded.Envelope.OccurredAt;

        public BoardCardHistoryRow Line(BoardCardRow card, BoardCardChange change) => new(card.Id, card.Board, Recorded.Sequence, At, Recorded.Envelope.Actor, change);

        public ValueTask<Result<BoardCardRow?>> Card(BoardCardId card) => Rows.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, Cancellation);

        public async ValueTask<Result<Unit>> Put(BoardCardRow card, BoardCardHistoryRow line)
        {
            var put = await Rows.Put(ViewNames.BoardCards, card.Id.Value, card, Cancellation).ConfigureAwait(false);
            return put.IsError ? put.Error : await Rows.Put(ViewNames.BoardCardHistory, BoardCardHistoryRow.Key(line.Card, line.Sequence), line, Cancellation).ConfigureAwait(false);
        }
    }
}
