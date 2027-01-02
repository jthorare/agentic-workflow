using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>In-memory fake for <see cref="IBoardWritePort"/> honoring name/title validation, duplicate board checks, idempotent card upsert and hands-off guards.</summary>
public sealed class FakeBoardWritePort : IBoardWritePort
{
    private readonly List<BoardToCreate> _boards = [];
    private readonly List<BoardCardToUpsert> _cardCalls = [];
    private readonly List<BoardCardToLink> _linkCalls = [];
    private readonly List<BoardCardToMove> _moveCalls = [];
    private readonly List<BoardMade> _created = [];
    private readonly Dictionary<BoardCardId, CardState> _cards = [];
    private readonly HashSet<BoardCardId> _handsOff = [];
    private int _ephemeralCounter;

    /// <summary>Recorded CreateBoard calls that succeeded.</summary>
    public IReadOnlyList<BoardToCreate> Boards => _boards;

    /// <summary>Recorded UpsertCard calls that succeeded.</summary>
    public IReadOnlyList<BoardCardToUpsert> Cards => _cardCalls;

    /// <summary>Recorded LinkCard calls that succeeded.</summary>
    public IReadOnlyList<BoardCardToLink> Links => _linkCalls;

    /// <summary>Recorded MoveCard calls that succeeded.</summary>
    public IReadOnlyList<BoardCardToMove> Moves => _moveCalls;

    /// <summary>Optional injected failure returned by every call while non-null.</summary>
    public Error? Fail { get; set; }

    /// <summary>Marks <paramref name="card"/> hands-off so subsequent automated upserts return SND-BOARD-003.</summary>
    /// <param name="card">The card id.</param>
    /// <param name="handsOff">True to mark hands-off; false to clear.</param>
    public void SetHandsOff(BoardCardId card, bool handsOff) =>
        _ = handsOff ? _handsOff.Add(card) : _handsOff.Remove(card);

    /// <inheritdoc />
    public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (Fail is not null)
        {
            return ValueTask.FromResult(Results.Failure<BoardMade>(Fail));
        }

        if (DefaultBoard.Name(board.Name) is not { } name)
        {
            return ValueTask.FromResult(Results.Failure<BoardMade>(SindriErrors.InvalidInput.With($"a board name is 1 to {DefaultBoard.MaxName} characters on one line")));
        }

        var repo = string.IsNullOrWhiteSpace(board.Repo) ? null : board.Repo.Trim();
        if (_created.Exists(b => string.Equals(b.Repo, repo, StringComparison.OrdinalIgnoreCase) && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return ValueTask.FromResult(Results.Failure<BoardMade>(SindriErrors.BoardNameTaken.With($"A board named '{name}' already exists")));
        }

        _boards.Add(board);
        var made = new BoardMade(BoardId.From(string.Create(CultureInfo.InvariantCulture, $"brd_{_created.Count + 1:D16}")), name, repo);
        _created.Add(made);
        return ValueTask.FromResult(Results.Success(made));
    }

    /// <inheritdoc />
    public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (ValidateCard(card) is { } error)
        {
            return ValueTask.FromResult(Results.Failure<BoardCardMade>(error));
        }

        var title = BoardCardRules.Line(card.Title, BoardCardRules.MaxTitle) ?? card.Title;
        var id = BoardCardIds.TryDeterministic(card.Board, card.LinearIssue, card.Workspace, card.LocalKey)
            ?? BoardCardIds.For(card.Board, BoardCardIds.Local(string.Create(CultureInfo.InvariantCulture, $"cmd-{++_ephemeralCounter}")));
        if (card.Evidence is { } evidence && Holder(Core.Events.BoardCardLinkKind.Evidence, evidence, id) is { } holder)
        {
            var held = _cards[holder];
            return ValueTask.FromResult(Results.Success(new BoardCardMade(holder, held.Board, held.Column, held.Version, Changed: false) { HeldElsewhere = true }));
        }

        if (_handsOff.Contains(id))
        {
            return ValueTask.FromResult(Results.Failure<BoardCardMade>(SindriErrors.CardHandsOff.With($"The card {id.Value} is hands-off")));
        }

        return ValueTask.FromResult(StoreCard(card, id, title));
    }

    /// <inheritdoc />
    public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (Fail is not null)
        {
            return ValueTask.FromResult(Results.Failure<BoardCardLinkedResult>(Fail));
        }

        if (_handsOff.Contains(link.Card))
        {
            return ValueTask.FromResult(Results.Failure<BoardCardLinkedResult>(SindriErrors.CardHandsOff.With($"The card {link.Card.Value} is hands-off")));
        }

        if (!_cards.TryGetValue(link.Card, out var existing))
        {
            return ValueTask.FromResult(Results.Failure<BoardCardLinkedResult>(SindriErrors.CardNotFound.With($"No card {link.Card.Value}")));
        }

        if (Holder(link.Kind, link.Reference, link.Card) is not null)
        {
            return ValueTask.FromResult(Results.Failure<BoardCardLinkedResult>(SindriErrors.CardLinkConflict.With($"{link.Reference} is linked to another card")));
        }

        var nextVersion = link.Primary && link.Kind == Core.Events.BoardCardLinkKind.Pr ? existing.Version + 1 : existing.Version;
        var primaryPr = link.Primary && link.Kind == Core.Events.BoardCardLinkKind.Pr ? link.Reference : existing.PrimaryPr;
        _cards[link.Card] = existing with { Version = nextVersion, PrimaryPr = primaryPr };
        _linkCalls.Add(link);
        return ValueTask.FromResult(Results.Success(new BoardCardLinkedResult(link.Card, nextVersion, primaryPr, Changed: true)));
    }

    /// <inheritdoc />
    public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        if (Fail is not null)
        {
            return ValueTask.FromResult(Results.Failure<BoardCardMovedResult>(Fail));
        }

        if (!_cards.TryGetValue(move.Card, out var existing))
        {
            return ValueTask.FromResult(Results.Failure<BoardCardMovedResult>(SindriErrors.CardNotFound.With($"No card {move.Card.Value}")));
        }

        if (_handsOff.Contains(move.Card))
        {
            return ValueTask.FromResult(Results.Failure<BoardCardMovedResult>(SindriErrors.CardHandsOff.With($"The card {move.Card.Value} is hands-off")));
        }

        if (DefaultBoard.Columns.FirstOrDefault(c => string.Equals(c, move.Column.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } column)
        {
            return ValueTask.FromResult(Results.Failure<BoardCardMovedResult>(SindriErrors.InvalidInput.With($"no column '{move.Column}'")));
        }

        var changed = !string.Equals(existing.Column, column, StringComparison.Ordinal);
        if (changed)
        {
            existing = existing with { Column = column, Version = existing.Version + 1 };
            _cards[move.Card] = existing;
        }

        _moveCalls.Add(move);
        return ValueTask.FromResult(Results.Success(new BoardCardMovedResult(move.Card, column, existing.Version, changed)));
    }

    private BoardCardId? Holder(Core.Events.BoardCardLinkKind kind, string reference, BoardCardId asking) =>
        _linkCalls.Find(l => l.Kind == kind && l.Card != asking && string.Equals(l.Reference, reference, StringComparison.Ordinal))?.Card;

    private static Error? ValidateEvidence(BoardCardToUpsert card) =>
        card.Evidence is null ? null
        : card.LinearIssue is null && card.LocalKey is null ? SindriErrors.InvalidInput.With("evidence needs a Linear issue or a local key")
        : BoardCardTarget.Of(Core.Events.BoardCardLinkKind.Evidence, card.Evidence) is null ? SindriErrors.InvalidInput.With("evidence is one line")
        : null;

    private Error? ValidateCard(BoardCardToUpsert card)
    {
        if (Fail is not null)
        {
            return Fail;
        }

        if (_created.TrueForAll(b => b.BoardId != card.Board))
        {
            return SindriErrors.BoardNotFound.With($"No board {card.Board.Value}");
        }

        if (BoardCardRules.Line(card.Title, BoardCardRules.MaxTitle) is null)
        {
            return SindriErrors.InvalidInput.With($"a card title is 1 to {BoardCardRules.MaxTitle} characters on one line");
        }

        if (card.LinearIssue is not null && card.LocalKey is not null)
        {
            return SindriErrors.InvalidInput.With("a card stands for a Linear issue or for local work, not both");
        }

        return card.LinearIssue is not null && BoardCardIds.Linear(card.LinearIssue, card.Workspace) is null
            ? SindriErrors.InvalidInput.With("a Linear issue is named by its id (a uuid, or linear:issue/<uuid>), not by its key")
            : ValidateEvidence(card);
    }

    private Result<BoardCardMade> StoreCard(BoardCardToUpsert card, BoardCardId id, string title)
    {
        var issueKey = card.IssueKey?.Trim();
        if (_cards.TryGetValue(id, out var existing))
        {
            var changed = !string.Equals(existing.Title, title, StringComparison.Ordinal)
                || !string.Equals(existing.IssueKey, issueKey, StringComparison.Ordinal)
                || (card.Notes is not null && !string.Equals(existing.Notes, card.Notes, StringComparison.Ordinal));
            if (changed)
            {
                existing = existing with { Title = title, IssueKey = issueKey, Notes = card.Notes ?? existing.Notes };
                _cards[id] = existing;
            }

            _cardCalls.Add(card);
            return Results.Success(new BoardCardMade(id, card.Board, existing.Column, existing.Version, changed));
        }

        var column = DefaultBoard.Columns.FirstOrDefault(c => card.Column is null || string.Equals(c, card.Column.Trim(), StringComparison.OrdinalIgnoreCase));
        if (column is null)
        {
            return Results.Failure<BoardCardMade>(SindriErrors.InvalidInput.With($"no column '{card.Column}'"));
        }

        var created = new CardState(card.Board, column, title, issueKey, Version: 1, Notes: card.Notes);
        _cards[id] = created;
        _cardCalls.Add(card);
        return Results.Success(new BoardCardMade(id, card.Board, column, created.Version, Changed: true));
    }

    private sealed record CardState(BoardId Board, string Column, string Title, string? IssueKey, long Version, string? PrimaryPr = null, string? Notes = null);
}
