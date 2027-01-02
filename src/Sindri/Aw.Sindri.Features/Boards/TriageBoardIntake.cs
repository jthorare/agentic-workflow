using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Places a Linear triage issue onto the dedicated 'Triage' board: finds an existing non-archived 'Triage' board (case-insensitive)
/// or creates one with the standard columns and Auto-move enabled, upserts the Linear card into 'To Do' (falling back to 'Backlog'),
/// attaches the Linear URL as an evidence link, and dispatches any column-bound 'enter' workflows for newly added cards.
/// </summary>
[AwService(AwServiceLifetime.Scoped, typeof(ITriageBoardIntake))]
internal sealed class TriageBoardIntake(
    CreateBoardService createBoard,
    BoardBindings bindings,
    IBoardCards cards,
    IBoardBindingDispatcher dispatcher,
    IProjectorStatus progress) : ITriageBoardIntake
{
    internal const string BoardName = "Triage";
    private const string PreferredColumn = "To Do";
    private const string FallbackColumn = "Backlog";
    private const string LinkSource = "linear:triage";
    private const int MaxIssueKey = 40;

    public async ValueTask<Result<TriageBoardCardAdded>> AddIssue(TriageBoardIssue issue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issue);
        var board = await FindOrCreateBoard(issue.Repo, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        return await PlaceCard(board.Value, issue, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardRow>> FindOrCreateBoard(string? repo, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, bindings.Ledger, "the triage board wasn't read", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var listed = await bindings.Views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var existing = listed.Value
            .Where(static b => !b.Archived && string.Equals(b.Name, BoardName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static b => b.CreatedAt)
            .FirstOrDefault();
        return existing is not null
            ? existing
            : await CreateTriageBoard(repo, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardRow>> CreateTriageBoard(string? repo, CancellationToken cancellationToken)
    {
        var created = await createBoard.Handle(new CreateBoardRequest(BoardName, Repo: repo), cancellationToken).ConfigureAwait(false);
        if (created.IsError && repo is not null && string.Equals(created.Error.Code, SindriErrors.InvalidInput.Code, StringComparison.Ordinal))
        {
            created = await createBoard.Handle(new CreateBoardRequest(BoardName, Repo: null), cancellationToken).ConfigureAwait(false);
        }

        if (created.IsError)
        {
            return created.Error;
        }

        var updated = await bindings.SetAutoMove(new SetBoardSettingsRequest(created.Value.Board.Id.Value, AutoMove: true), cancellationToken).ConfigureAwait(false);
        return updated.IsError ? updated.Error : updated.Value.Board;
    }

    private async ValueTask<Result<TriageBoardCardAdded>> PlaceCard(BoardRow board, TriageBoardIssue issue, CancellationToken cancellationToken)
    {
        var column = PickColumn(board.Columns);
        var source = BoardCardIds.Linear(issue.Record, WorkspaceFromUrl(issue.Url)) ?? BoardCardIds.Local(issue.Record);
        var found = await Existing(board.Id, source, CleanKey(issue.Key), cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var removed = await LeftAlone(board.Id, found.Value, CleanKey(issue.Key), cancellationToken).ConfigureAwait(false);
        if (removed.IsError)
        {
            return removed.Error;
        }

        if (removed.Value is { } gone)
        {
            return new TriageBoardCardAdded(board.Id, board.Name, gone.Id, gone.Column);
        }

        var upserted = await cards.Upsert(new BoardCardUpsert(board.Id, source, CleanTitle(issue), CleanKey(issue.Key), column), cancellationToken).ConfigureAwait(false);
        if (upserted.IsError)
        {
            return upserted.Error;
        }

        var linked = await LinkLinearUrl(upserted.Value.Card, issue.Url, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var dispatched = found.Value is null
            ? await DispatchEnter(upserted.Value.Card, cancellationToken).ConfigureAwait(false)
            : Results.Success<WorkflowRunId?>(value: null);
        return dispatched.IsError
            ? dispatched.Error
            : new TriageBoardCardAdded(board.Id, board.Name, upserted.Value.Card.Id, upserted.Value.Card.Column, dispatched.Value);
    }

    // the board's card the issue's write lands on, or null when it adds one
    private async ValueTask<Result<BoardCardRow?>> Existing(BoardId board, BoardCardSource source, string? issueKey, CancellationToken cancellationToken)
    {
        var standing = await BoardCardStanding.Of(bindings.Views, board, source, issueKey, cancellationToken).ConfigureAwait(false);
        return standing.IsError
            ? standing.Error
            : await bindings.Views.Get<BoardCardRow>(ViewNames.BoardCards, standing.Value.Value, cancellationToken).ConfigureAwait(false);
    }

    // the card triage writes nothing on: a hands-off one, its title and links included, or a removed one for the same issue under another source, which must not come back
    private async ValueTask<Result<BoardCardRow?>> LeftAlone(BoardId board, BoardCardRow? existing, string? issueKey, CancellationToken cancellationToken)
    {
        if (existing is { HandsOff: true })
        {
            return Results.Success<BoardCardRow?>(existing);
        }

        if (existing is { Removed: false } || issueKey is null)
        {
            return Results.Success<BoardCardRow?>(value: null);
        }

        var rows = await bindings.Views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        return rows.IsError
            ? rows.Error
            : rows.Value.FirstOrDefault(c => c.Removed && string.Equals(c.IssueKey?.Trim(), issueKey, StringComparison.OrdinalIgnoreCase));
    }

    private async ValueTask<Result<Unit>> LinkLinearUrl(BoardCardRow card, string? url, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url) || WorkflowMarks.Is(url) || BoardCardTarget.Of(BoardCardLinkKind.Evidence, url) is null)
        {
            return Unit.Value;
        }

        var linked = await cards.Link(new BoardCardLinking(card.Id, BoardCardLinkKind.Evidence, url.Trim(), From: LinkSource), cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : Unit.Value;
    }

    private async ValueTask<Result<WorkflowRunId?>> DispatchEnter(BoardCardRow card, CancellationToken cancellationToken)
    {
        var runs = await dispatcher.DispatchTransition(
            new BoardBindingTransition(card.Id, card.Version, BoardBindingRules.EventEnter, FromColumn: null, ToColumn: card.Column),
            cancellationToken).ConfigureAwait(false);
        return runs.IsError ? runs.Error : Results.Success<WorkflowRunId?>(runs.Value.Count > 0 ? runs.Value[0] : null);
    }

    private static string PickColumn(IReadOnlyList<string> columns) =>
        BoardCardRules.Column(columns, PreferredColumn)
        ?? BoardCardRules.Column(columns, FallbackColumn)
        ?? columns[0];

    private static string CleanTitle(TriageBoardIssue issue)
    {
        var raw = string.IsNullOrWhiteSpace(issue.Title) ? issue.Key : issue.Title;
        var clean = SafeText.Line(SafeText.Escape(raw), BoardCardRules.MaxTitle);
        return clean.Length > 0 ? clean : SafeText.Line(SafeText.Escape(issue.Key), BoardCardRules.MaxTitle);
    }

    private static string? CleanKey(string key) =>
        string.IsNullOrWhiteSpace(key) ? null : SafeText.Line(SafeText.Escape(key), MaxIssueKey);

    private static string? WorkspaceFromUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !string.Equals(uri.Host, "linear.app", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[0] : null;
    }
}
