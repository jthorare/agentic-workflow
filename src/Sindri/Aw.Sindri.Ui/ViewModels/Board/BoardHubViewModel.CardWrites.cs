using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Card move, Hands-off toggle, and PR-only auto-promotion writes (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private const int MaxPromotedCardTitleLength = 300;

    private readonly record struct ResolvedBoardCard(
        string CardId,
        long? Version,
        string? Column,
        bool Promoted,
        bool UseLocalFallback,
        bool WasSelected);

    private async Task<Error?> MoveCardAsync(BoardCardViewModel card, string targetColumn, CancellationToken cancellationToken)
    {
        if (!card.IsDraggable)
        {
            return null;
        }

        if (_url is not { } url)
        {
            ApplyLocalMove(card, targetColumn);
            return null;
        }

        var resolved = await ResolveStoredCardAsync(url, card, excludeColumn: targetColumn, cancellationToken).ConfigureAwait(true);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        return resolved.Value.UseLocalFallback
            ? FinishLocalMove(card, targetColumn)
            : await CommitCardMoveAsync(url, card, resolved.Value, targetColumn, cancellationToken).ConfigureAwait(true);
    }

    private Error? FinishLocalMove(BoardCardViewModel card, string targetColumn)
    {
        ApplyLocalMove(card, targetColumn);
        return null;
    }

    private async Task<Error?> CommitCardMoveAsync(
        Uri url,
        BoardCardViewModel card,
        ResolvedBoardCard target,
        string targetColumn,
        CancellationToken cancellationToken)
    {
        if (target.Promoted && string.Equals(target.Column, targetColumn, StringComparison.OrdinalIgnoreCase))
        {
            ApplyLocalMove(card, targetColumn, target.Version);
            await RefreshAfterCardWriteAsync(url, target, followUp: true, cancellationToken).ConfigureAwait(true);
            return null;
        }

        var moved = await _api.MoveBoardCard(url, target.CardId, targetColumn, target.Version, cancellationToken).ConfigureAwait(true);
        if (moved.IsError)
        {
            return moved.Error.IsNotFound() ? FinishLocalMove(card, targetColumn) : moved.Error;
        }

        ApplyLocalMove(card, targetColumn, moved.Value.Card?.Version);
        await RefreshAfterCardWriteAsync(url, target, followUp: true, cancellationToken).ConfigureAwait(true);
        return null;
    }

    private void ApplyLocalMove(BoardCardViewModel card, string targetColumn, long? version = null)
    {
        card.ApplyColumn(targetColumn, version);
        var all = Columns.SelectMany(static c => c.All).ToList();
        foreach (var col in Columns)
        {
            col.Show(all.Where(c => string.Equals(c.Column, col.Key, StringComparison.OrdinalIgnoreCase)), FiltersLeftBehind, FilterQuery);
        }

        RecomputeStripMetrics();
    }

    private async Task<Error?> SetCardHandsOffAsync(BoardCardViewModel card, bool on, CancellationToken cancellationToken)
    {
        if (!card.IsDraggable)
        {
            return null;
        }

        if (_url is not { } url)
        {
            return FinishLocalHandsOff(card, on);
        }

        var resolved = await ResolveStoredCardAsync(url, card, excludeColumn: null, cancellationToken).ConfigureAwait(true);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var target = resolved.Value;
        if (target.UseLocalFallback)
        {
            return FinishLocalHandsOff(card, on);
        }

        var changed = await _api.SetBoardCardHandsOff(url, target.CardId, on, target.Version, cancellationToken).ConfigureAwait(true);
        if (changed.IsError)
        {
            return changed.Error.IsNotFound() ? FinishLocalHandsOff(card, on) : changed.Error;
        }

        ApplyLocalHandsOff(card, on, changed.Value.Card?.Version);
        await RefreshAfterCardWriteAsync(url, target, followUp: false, cancellationToken).ConfigureAwait(true);
        return null;
    }

    private Error? FinishLocalHandsOff(BoardCardViewModel card, bool on)
    {
        ApplyLocalHandsOff(card, on);
        return null;
    }

    private void ApplyLocalHandsOff(BoardCardViewModel card, bool on, long? version = null)
    {
        card.ApplyHandsOff(on, version);
        RecomputeStripMetrics();
    }

    private async Task<Result<ResolvedBoardCard>> ResolveStoredCardAsync(
        Uri url,
        BoardCardViewModel card,
        string? excludeColumn,
        CancellationToken cancellationToken)
    {
        var wasSelected = ReferenceEquals(SelectedCard, card);
        if (!card.IsPrOnly)
        {
            return new ResolvedBoardCard(card.Id, card.Version > 0 ? card.Version : null, card.Column, Promoted: false, UseLocalFallback: false, wasSelected);
        }

        var promoted = await PromotePrOnlyCardAsync(url, card, excludeColumn, cancellationToken).ConfigureAwait(true);
        if (promoted.IsError)
        {
            return promoted.Error.IsNotFound()
                ? new ResolvedBoardCard(card.Id, Version: null, card.Column, Promoted: false, UseLocalFallback: true, wasSelected)
                : promoted.Error;
        }

        return promoted.Value is { Id.Length: > 0 } row
            ? new ResolvedBoardCard(row.Id, row.Version > 0 ? row.Version : null, row.Column, Promoted: true, UseLocalFallback: false, wasSelected)
            : new ResolvedBoardCard(card.Id, Version: null, card.Column, Promoted: false, UseLocalFallback: true, wasSelected);
    }

    private async Task<Result<BoardCardRowView?>> PromotePrOnlyCardAsync(Uri url, BoardCardViewModel card, string? excludeColumn, CancellationToken cancellationToken)
    {
        if (_board is not { } boardId)
        {
            return Results.Success<BoardCardRowView?>(value: null);
        }

        var primaryPr = card.PrimaryPr.Length > 0 ? card.PrimaryPr : card.Id;
        var title = card.Title.Length > MaxPromotedCardTitleLength ? card.Title[..MaxPromotedCardTitleLength] : card.Title;
        var initialColumn = ResolvePromotionColumn(card.Column, excludeColumn);
        var added = await _api.AddBoardCard(
            url,
            new AddBoardCardBody(boardId, title, initialColumn, LocalKey: "pr:" + primaryPr, PrimaryPr: primaryPr),
            cancellationToken).ConfigureAwait(true);
        return added.IsError ? added.Error : Results.Success(added.Value.Card);
    }

    private string? ResolvePromotionColumn(string currentColumn, string? excludeColumn)
    {
        if (_boardColumns.FirstOrDefault(c => string.Equals(c, currentColumn, StringComparison.OrdinalIgnoreCase)) is { } exact
            && (excludeColumn is null || !string.Equals(exact, excludeColumn, StringComparison.OrdinalIgnoreCase)))
        {
            return exact;
        }

        if (_boardColumns.FirstOrDefault(c =>
            !BoardColumnViewModel.IsDoneName(c)
            && (excludeColumn is null || !string.Equals(c, excludeColumn, StringComparison.OrdinalIgnoreCase))) is { } fallback)
        {
            return fallback;
        }

        return _boardColumns.FirstOrDefault(c => string.Equals(c, excludeColumn, StringComparison.OrdinalIgnoreCase))
            ?? (_boardColumns.Count > 0 ? _boardColumns[0] : null);
    }

    private async Task RefreshAfterCardWriteAsync(Uri url, ResolvedBoardCard target, bool followUp, CancellationToken cancellationToken)
    {
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        if (target.Promoted && target.WasSelected && _cards.TryGetValue((0, target.CardId), out var stored))
        {
            SelectCard(stored);
        }

        if (followUp)
        {
            ScheduleFollowUpRefresh(url);
        }
    }
}
