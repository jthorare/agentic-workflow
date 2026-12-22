using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Pulls stored Linear issues for a project-backed board from <see cref="IContextIssues.IssueList"/> and upserts them onto the board via <see cref="IBoardCards"/> (issue 5524).
/// Preserves immutable Linear UUID card identity, maps Linear state types to columns, never touches hands-off cards, never drops existing PR links or history, and attributes
/// every write to the active <see cref="CallerContext"/>.
/// </summary>
internal sealed partial class BoardLinearProjectSync(
    IViewReader views,
    IApprovedProfile approvals,
    IContextEngine engine,
    IBoardCards cards,
    ICardAutomationGate gate,
    ICallerContextAccessor callers,
    ILinearAssignments? assignments = null,
    BoardWriter? writer = null,
    IProjectorStatus? progress = null,
    ILedgerStore? ledger = null)
{
    private const int MaxPages = 20;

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

    /// <summary>Syncs all Linear issues belonging to <paramref name="board"/>'s linked project onto the board.</summary>
    internal async ValueTask<Result<SyncBoardLinearResponse>> SyncBoard(BoardRow board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (board.Assignee is not null)
        {
            return await SyncAssigned(board.Id, cancellationToken).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(board.ProjectKey))
        {
            return SindriErrors.InvalidInput.With($"Board {board.Id.Value} is not linked to a Linear project");
        }

        var resolved = await ResolveProjectKey(views, board.ProjectKey, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError || resolved.Value is not { } canonical || !DefaultBoard.TryLinearProjectKey(canonical, out var projectSuffix) || !ExternalId.TryFrom(projectSuffix, out var externalId))
        {
            return resolved.IsError ? resolved.Error : SindriErrors.InvalidInput.With($"'{board.ProjectKey}' is not a valid Linear project key");
        }

        var scopes = await Scopes(cancellationToken).ConfigureAwait(false);
        if (scopes.IsError)
        {
            return scopes.Error;
        }

        var issues = await ReadIssues(externalId, scopes.Value.Caller, cancellationToken).ConfigureAwait(false);
        if (issues.IsError)
        {
            return issues.Error;
        }

        var workspace = await Workspace(scopes.Value.Owner, cancellationToken).ConfigureAwait(false);
        var existing = await ExistingCards(board.Id, cancellationToken).ConfigureAwait(false);
        return existing.IsError
            ? existing.Error
            : await ApplyAll(new SyncTarget(board, canonical, existing.Value, workspace), issues.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SyncBoardLinearResponse>> ApplyAll(SyncTarget target, List<LinearIssueRow> issues, CancellationToken cancellationToken)
    {
        var counts = new Counts();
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

    private async ValueTask<Result<IssueOutcome>> SyncIssue(SyncTarget target, LinearIssueRow issue, CancellationToken cancellationToken)
    {
        var issueWorkspace = target.Workspace ?? WorkspaceFromUrl(issue.Url);
        var source = BoardCardIds.Linear(issue.Key.Value, issueWorkspace) ?? BoardCardIds.Local(issue.Key.Value);
        var cardId = BoardCardIds.For(target.Board.Id, source);
        var hasCard = target.Existing.TryGetValue(cardId, out var current);
        var column = BoardLinearColumnMap.Map(issue.Fields.StateType, target.Board.Columns, hasCard);
        // why: a removed card for the same issue under another source (added by hand) must not come back as a Linear card
        var removed = !hasCard && target.Existing.Values.Any(c => c.Removed && string.Equals(c.IssueKey?.Trim(), issue.Fields.Identifier?.Trim(), StringComparison.OrdinalIgnoreCase) && c.IssueKey is not null);
        if (column is null || removed || current is { HandsOff: true } or { Archived: true })
        {
            return IssueOutcome.Skip();
        }

        var upsert = Wanted(target.Board.Id, source, issue.Title, issue.Fields.Identifier, issue.Key.Value, column);
        return hasCard
            ? await UpdateExisting(cardId, upsert, column, cancellationToken).ConfigureAwait(false)
            : await AddNew(upsert, cancellationToken).ConfigureAwait(false);
    }

    private static BoardCardUpsert Wanted(BoardId board, BoardCardSource source, string? rawTitle, string? identifier, string fallback, string column)
    {
        var title = SafeText.Line(SafeText.Escape(string.IsNullOrWhiteSpace(rawTitle) ? identifier ?? string.Empty : rawTitle), BoardCardRules.MaxTitle);
        if (title.Length == 0)
        {
            title = SafeText.Line(SafeText.Escape(fallback), BoardCardRules.MaxTitle);
        }

        var issueKey = string.IsNullOrWhiteSpace(identifier) ? null : SafeText.Line(SafeText.Escape(identifier), 40);
        return new BoardCardUpsert(board, source, title, issueKey, column);
    }

    private async ValueTask<Result<IssueOutcome>> AddNew(BoardCardUpsert upsert, CancellationToken cancellationToken)
    {
        var written = await cards.Upsert(upsert, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : written.Value.Changed ? IssueOutcome.Add(written.Value.Sequence) : IssueOutcome.Skip();
    }

    private async ValueTask<Result<IssueOutcome>> UpdateExisting(BoardCardId cardId, BoardCardUpsert upsert, string column, CancellationToken cancellationToken)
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

    private async ValueTask<Result<List<LinearIssueRow>>> ReadIssues(ExternalId projectId, ContextScope scope, CancellationToken cancellationToken)
    {
        var filter = new LinearIssueFilter(Project: projectId, Limit: LinearIssueFilter.MaxLimit);
        var issues = new List<LinearIssueRow>();
        LinearIssueCursor? cursor = null;
        for (var pageIndex = 0; pageIndex < MaxPages; pageIndex++)
        {
            var page = await engine.IssueList(filter, cursor, scope, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            issues.AddRange(page.Value.Issues);
            if (page.Value.Next is null)
            {
                break;
            }

            cursor = page.Value.Next;
        }

        return issues;
    }

    private async ValueTask<Result<Dictionary<BoardCardId, BoardCardRow>>> ExistingCards(BoardId boardId, CancellationToken cancellationToken)
    {
        var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, boardId.Value, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : rows.Value.ToDictionary(static r => r.Id);
    }

    private async ValueTask<string?> Workspace(ContextScope ownerScope, CancellationToken cancellationToken)
    {
        var ws = await engine.WorkspaceUrlKey(ownerScope, cancellationToken).ConfigureAwait(false);
        return ws.IsSuccess ? ws.Value : null;
    }

    private async ValueTask<Result<(ContextScope Caller, ContextScope Owner)>> Scopes(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError || approved.Value is not { } loaded)
        {
            return approved.IsError ? approved.Error : SindriErrors.ProfileMissing.With("no profile yet (fix: sindri repo add <path>)");
        }

        ProfileRepoEntry[] repos = [.. (loaded.Profile.Repos ?? []).Select(static r => new ProfileRepoEntry(r.Name, r.Path))];
        var usable = ScopeRules.Usable(repos);
        var caller = callers.Current switch
        {
            { Class: CallerClass.Human } => new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http),
            { Class: CallerClass.Session, IsMate: true } => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Http),
            { Class: CallerClass.Session } s => new ContextCaller(ContextCallerKind.Session, s.Repo is { } r && ContextRepoName.TryFrom(r.Value, out var name) ? name : null, ContextClient.Http),
            _ => new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service),
        };
        return (new ContextScope(loaded.Profile.Context, usable, caller), new ContextScope(loaded.Profile.Context, usable, new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http)));
    }

    private static string? WorkspaceFromUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !string.Equals(uri.Host, "linear.app", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[0] : null;
    }

    private static long? Max(long? a, long? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private sealed record SyncTarget(BoardRow Board, string CanonicalProjectKey, Dictionary<BoardCardId, BoardCardRow> Existing, string? Workspace);

    private sealed record IssueOutcome(OutcomeKind Kind, long? Sequence)
    {
        internal static IssueOutcome Add(long? seq) => new(OutcomeKind.Added, seq);

        internal static IssueOutcome Update(long? seq) => new(OutcomeKind.Updated, seq);

        internal static IssueOutcome Skip() => new(OutcomeKind.Skipped, Sequence: null);
    }

    private enum OutcomeKind { Added, Updated, Skipped }

    private sealed class Counts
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
