using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Pulls stored Linear issues for a project-backed board from <see cref="BoardLinearIssueSource"/> and upserts them onto the board through <see cref="BoardLinearCardWriter"/> (issue 5524).
/// Preserves immutable Linear UUID card identity, maps Linear state types to columns, never touches hands-off cards, never drops existing PR links or history, and attributes
/// every write to the caller. An assigned-to-me board goes to <see cref="BoardLinearAssignedSync"/>.
/// </summary>
internal sealed class BoardLinearProjectSync(IViewReader views, BoardLinearIssueSource source, BoardLinearCardWriter writer, BoardLinearAssignedSync assigned)
{
    /// <summary>Validates and resolves a typed project key ('linear:project/&lt;id&gt;' or attached 'prj_...') to a canonical Linear project key, or null when blank.</summary>
    internal static async ValueTask<Result<string?>> ResolveProjectKey(IViewReader views, string? typed, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return Results.Success<string?>(value: null);
        }

        var key = typed.Trim();
        if (DefaultBoard.TryLinearProjectKey(key, out var rawKey))
        {
            return Results.Success<string?>(DefaultBoard.LinearProjectPrefix + rawKey);
        }

        if (!ProjectId.TryFrom(key, out var projectId))
        {
            return SindriErrors.InvalidInput.With($"'{key}' is not a Linear project key (expected linear:project/<id> or an attached project id prj_...)");
        }

        var attached = await views.Get<ProjectAttachedRow>(ViewNames.ProjectAttached, projectId.Value, cancellationToken).ConfigureAwait(false);
        if (attached.IsError)
        {
            return attached.Error;
        }

        return attached.Value?.Linear is { } linear && DefaultBoard.TryLinearProjectKey(linear, out var attachedKey)
            ? Results.Success<string?>(DefaultBoard.LinearProjectPrefix + attachedKey)
            : SindriErrors.InvalidInput.With($"Project '{key}' is not linked to a Linear project");
    }

    /// <summary>Who the profile's Linear key belongs to, for binding a board.</summary>
    internal ValueTask<Result<BoardAssignee>> Connected(CancellationToken cancellationToken) => assigned.Connected(cancellationToken);

    /// <summary>Syncs all Linear issues belonging to <paramref name="board"/>'s linked project onto the board.</summary>
    internal async ValueTask<Result<SyncBoardLinearResponse>> SyncBoard(BoardRow board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (board.Assignee is not null)
        {
            return await assigned.Sync(board.Id, cancellationToken).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(board.ProjectKey))
        {
            return SindriErrors.InvalidInput.With($"Board {board.Id.Value} is not linked to a Linear project");
        }

        var project = await LinkedProject(board.ProjectKey, cancellationToken).ConfigureAwait(false);
        if (project.IsError)
        {
            return project.Error;
        }

        var read = await source.Read(project.Value.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var existing = await BoardLinearCardWriter.ExistingCards(views, board.Id, cancellationToken).ConfigureAwait(false);
        return existing.IsError
            ? existing.Error
            : await ApplyAll(new BoardLinearCardWriter.SyncTarget(board, project.Value.Key, existing.Value, read.Value.Workspace), read.Value.Issues, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(string Key, ExternalId Id)>> LinkedProject(string projectKey, CancellationToken cancellationToken)
    {
        var resolved = await ResolveProjectKey(views, projectKey, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        return resolved.Value is { } canonical && DefaultBoard.TryLinearProjectKey(canonical, out var suffix) && ExternalId.TryFrom(suffix, out var id)
            ? (canonical, id)
            : SindriErrors.InvalidInput.With($"'{projectKey}' is not a valid Linear project key");
    }

    private async ValueTask<Result<SyncBoardLinearResponse>> ApplyAll(BoardLinearCardWriter.SyncTarget target, IReadOnlyList<LinearIssueRow> issues, CancellationToken cancellationToken)
    {
        var counts = new BoardLinearCardWriter.Counts();
        foreach (var issue in issues)
        {
            var outcome = await SyncIssue(target, issue, cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                return outcome.Error;
            }

            counts.Record(outcome.Value);
        }

        return new SyncBoardLinearResponse(target.Board.Id, target.CanonicalProjectKey, counts.Added, counts.Updated, counts.Skipped, issues.Count, counts.MaxSequence);
    }

    private async ValueTask<Result<BoardLinearCardWriter.IssueOutcome>> SyncIssue(BoardLinearCardWriter.SyncTarget target, LinearIssueRow issue, CancellationToken cancellationToken)
    {
        var cardSource = SourceOf(target.Workspace, issue);
        var cardId = BoardCardIds.For(target.Board.Id, cardSource);
        var hasCard = target.Existing.TryGetValue(cardId, out var current);
        var column = BoardLinearColumnMap.Map(issue.Fields.StateType, target.Board.Columns, hasCard);
        // why: a removed card for the same issue under another source (added by hand) must not come back as a Linear card
        var removed = !hasCard && RemovedByKey(target.Existing.Values, issue.Fields.Identifier);
        if (column is null || removed || current is { HandsOff: true } or { Archived: true })
        {
            return BoardLinearCardWriter.IssueOutcome.Skip();
        }

        var text = new BoardLinearCardWriter.CardText(issue.Title, issue.Fields.Identifier, issue.Key.Value);
        var upsert = BoardLinearCardWriter.Wanted(target.Board.Id, cardSource, text, column);
        return hasCard
            ? await writer.Update(cardId, upsert, column, cancellationToken).ConfigureAwait(false)
            : await writer.Add(upsert, cancellationToken).ConfigureAwait(false);
    }

    private static BoardCardSource SourceOf(string? workspace, LinearIssueRow issue) =>
        BoardCardIds.Linear(issue.Key.Value, workspace ?? WorkspaceFromUrl(issue.Url)) ?? BoardCardIds.Local(issue.Key.Value);

    private static bool RemovedByKey(IEnumerable<BoardCardRow> cards, string? identifier) =>
        cards.Any(c => c.Removed && c.IssueKey is not null && string.Equals(c.IssueKey.Trim(), identifier?.Trim(), StringComparison.OrdinalIgnoreCase));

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
