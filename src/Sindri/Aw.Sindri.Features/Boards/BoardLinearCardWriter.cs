using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Writes one Linear issue's card for both Linear syncs, through the card writer and the card's automation gate: a hands-off or archived card is left as it is.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The per-card automation lock.</param>
internal sealed class BoardLinearCardWriter(IBoardCards cards, ICardAutomationGate gate)
{
    /// <summary>The card an issue asks for: its title and key escaped and cut to a card's limits.</summary>
    internal static BoardCardUpsert Wanted(BoardId board, BoardCardSource source, CardText text, string column)
    {
        var title = SafeText.Line(SafeText.Escape(string.IsNullOrWhiteSpace(text.Title) ? text.Identifier ?? string.Empty : text.Title), BoardCardRules.MaxTitle);
        if (title.Length == 0)
        {
            title = SafeText.Line(SafeText.Escape(text.Fallback), BoardCardRules.MaxTitle);
        }

        var issueKey = string.IsNullOrWhiteSpace(text.Identifier) ? null : SafeText.Line(SafeText.Escape(text.Identifier), 40);
        return new BoardCardUpsert(board, source, title, issueKey, column);
    }

    /// <summary>The board's cards by id.</summary>
    internal static async ValueTask<Result<Dictionary<BoardCardId, BoardCardRow>>> ExistingCards(IViewReader views, BoardId boardId, CancellationToken cancellationToken)
    {
        var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, boardId.Value, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : rows.Value.ToDictionary(static r => r.Id);
    }

    /// <summary>Adds a card the board doesn't hold.</summary>
    internal async ValueTask<Result<IssueOutcome>> Add(BoardCardUpsert upsert, CancellationToken cancellationToken)
    {
        var written = await cards.Upsert(upsert, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : written.Value.Changed ? IssueOutcome.Add(written.Value.Sequence) : IssueOutcome.Skip();
    }

    /// <summary>Brings a held card's text and column up to date, under its automation lock.</summary>
    internal async ValueTask<Result<IssueOutcome>> Update(BoardCardId cardId, BoardCardUpsert upsert, string column, CancellationToken cancellationToken)
    {
        var guarded = await gate.Automated(cardId, (fresh, ct) => UpdateGuarded(fresh, upsert, column, ct), cancellationToken).ConfigureAwait(false);
        return guarded.IsError && string.Equals(guarded.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
            ? IssueOutcome.Skip()
            : guarded;
    }

    private async ValueTask<Result<IssueOutcome>> UpdateGuarded(BoardCardRow fresh, BoardCardUpsert upsert, string column, CancellationToken cancellationToken)
    {
        if (fresh.Archived)
        {
            return IssueOutcome.Skip();
        }

        var upserted = await cards.Upsert(upsert, cancellationToken).ConfigureAwait(false);
        if (upserted.IsError)
        {
            return upserted.Error;
        }

        var changed = upserted.Value.Changed;
        var seq = upserted.Value.Sequence;
        if (!string.Equals(fresh.Column, column, StringComparison.OrdinalIgnoreCase))
        {
            var moved = await cards.Move(new BoardCardMoving(fresh.Id, column, Version: upserted.Value.Card.Version, Automated: true), cancellationToken).ConfigureAwait(false);
            if (moved.IsError)
            {
                return string.Equals(moved.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
                    ? changed ? IssueOutcome.Update(seq) : IssueOutcome.Skip()
                    : moved.Error;
            }

            changed |= moved.Value.Changed;
            seq = Max(seq, moved.Value.Sequence);
        }

        return changed ? IssueOutcome.Update(seq) : IssueOutcome.Skip();
    }

    /// <summary>The higher of two ledger sequences; null when neither wrote.</summary>
    internal static long? Max(long? a, long? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    /// <summary>What an issue offers for its card's title and key.</summary>
    internal sealed record CardText(string? Title, string? Identifier, string Fallback);

    /// <summary>The board one sync writes to.</summary>
    internal sealed record SyncTarget(BoardRow Board, string CanonicalProjectKey, Dictionary<BoardCardId, BoardCardRow> Existing, string? Workspace);

    /// <summary>What one issue did to its card.</summary>
    internal sealed record IssueOutcome(OutcomeKind Kind, long? Sequence)
    {
        internal static IssueOutcome Add(long? seq) => new(OutcomeKind.Added, seq);

        internal static IssueOutcome Update(long? seq) => new(OutcomeKind.Updated, seq);

        internal static IssueOutcome Skip() => new(OutcomeKind.Skipped, Sequence: null);
    }

    internal enum OutcomeKind { Added, Updated, Skipped }

    /// <summary>The tally of one sync.</summary>
    internal sealed class Counts
    {
        internal int Added { get; private set; }

        internal int Updated { get; private set; }

        internal int Skipped { get; private set; }

        internal long? MaxSequence { get; private set; }

        internal void Record(IssueOutcome outcome)
        {
            switch (outcome.Kind)
            {
                case OutcomeKind.Added: Added++; break;
                case OutcomeKind.Updated: Updated++; break;
                case OutcomeKind.Skipped:
                default: Skipped++; break;
            }

            MaxSequence = Max(MaxSequence, outcome.Sequence);
        }
    }
}
