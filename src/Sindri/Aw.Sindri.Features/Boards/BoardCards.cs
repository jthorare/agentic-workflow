using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The card writer (issue 5247), the first production writer of the 'board.card.*' events. Every write waits for the views to reach the ledger's head through
/// <see cref="ViewsReady.Wait"/>, reads the card and decides on what it read (<see cref="BoardCardRules"/>). A change that bumps the card's version (a move, the hands-off flag, a
/// reopen by hand, a primary PR) shares the card's version slot (<c lang="text">board.card:&lt;card&gt;:v&lt;version&gt;</c>), so of two writers one wins, whatever each wrote, and
/// the other reads again (<see cref="Tries"/> times, then SND-CARD-409). A title or key edit keeps the version and is keyed by its text and the card's last history sequence. An add
/// is keyed by the card's id (the loser reads the card again and updates it), a link by the card and the target, and a reopen by a revert PR by the card and that PR (under the
/// card's lock, <see cref="ICardAutomationGate"/>): a second delivery of any of them writes nothing. Titles, workspaces, reasons and notes are scrubbed.
/// </summary>
/// <param name="views">The boards, the cards and their history.</param>
/// <param name="ledger">Appends the events.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="progress">How far the views are.</param>
/// <param name="scrubber">Redacts the text a card stores.</param>
/// <param name="gate">The per-card automation lock, guarding automated revert reopens against a concurrent hands-off write.</param>
internal sealed partial class BoardCards(IViewReader views, ILedgerStore ledger, HeldLease held, EventFactory events, IProjectorStatus progress, ITextScrubber scrubber, ICardAutomationGate gate) : IBoardCards
{
    /// <summary>How many times a write that lost a race reads the card again.</summary>
    internal const int Tries = 3;

    private const int MaxIssueKey = 40;

    public async ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upsert);
        if (held.Current is not { } grant)
        {
            return NotRunning();
        }

        var wanted = Wanted(upsert);
        if (wanted.IsError)
        {
            return wanted.Error;
        }

        var id = BoardCardIds.For(upsert.Board, wanted.Value.Source);
        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var written = await UpsertOnce(wanted.Value, grant, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            if (written.Value is { } done)
            {
                return done;
            }
        }

        return Raced(id);
    }

    public async ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError || row.Value is null)
        {
            return row.IsError ? row.Error : Results.Success<BoardCardDetail?>(value: null);
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Value, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : BoardCardDetail.Of(row.Value, lines.Value);
    }

    private Result<BoardCardUpsert> Wanted(BoardCardUpsert upsert)
    {
        if (Text(upsert.Title, BoardCardRules.MaxTitle) is not { } title)
        {
            return SindriErrors.InvalidInput.With($"a card title is 1 to {BoardCardRules.MaxTitle} characters on one line");
        }

        if (upsert.IssueKey is not null && BoardCardRules.Line(upsert.IssueKey, MaxIssueKey) is null)
        {
            return SindriErrors.InvalidInput.With($"an issue key is 1 to {MaxIssueKey} characters on one line");
        }

        if (!BoardCardRules.TryWorkspace(upsert.Source.Workspace, out var cleanWorkspace))
        {
            return SindriErrors.InvalidInput.With($"a workspace is 1 to {BoardCardRules.MaxWorkspace} characters on one line");
        }

        var workspace = cleanWorkspace is null ? null : Text(cleanWorkspace, BoardCardRules.MaxWorkspace);
        if (cleanWorkspace is not null && workspace is null)
        {
            return SindriErrors.InvalidInput.With($"a workspace is 1 to {BoardCardRules.MaxWorkspace} characters on one line");
        }

        var primaryPr = WantedPr(upsert.PrimaryPr);
        return primaryPr.IsError
            ? primaryPr.Error
            : upsert with { Title = title, IssueKey = upsert.IssueKey?.Trim(), Source = upsert.Source with { Workspace = workspace }, PrimaryPr = primaryPr.Value };
    }

    private static Result<string?> WantedPr(string? pr) =>
        pr is null ? Results.Success<string?>(value: null)
        : BoardCardTarget.Of(BoardCardLinkKind.Pr, pr) is { } target ? Results.Success<string?>(BoardCardTarget.Reference(target))
        : SindriErrors.InvalidInput.With("a PR is named owner/name#42");

    // one read and one decision: the card, or null when another writer recorded the add or the update first
    private async ValueTask<Result<BoardCardWritten?>> UpsertOnce(BoardCardUpsert upsert, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var found = await Upserting(upsert, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var (board, id, card) = found.Value;
        var step = new UpsertStep(Keyed(upsert, board, card), id, board, grant);
        var prLines = await CheckOptionalPrimaryPr(step, card, cancellationToken).ConfigureAwait(false);
        if (prLines.IsError)
        {
            return prLines.Error;
        }

        var written = await WriteStanding(step, card, cancellationToken).ConfigureAwait(false);
        if (written.IsError || written.Value is not { } done)
        {
            return written;
        }

        return upsert.PrimaryPr is { } primaryPr && prLines.Value is { } lines
            ? await AttachPrimaryPr(done, primaryPr, lines, grant, cancellationToken).ConfigureAwait(false)
            : done;
    }

    // a typed title that names a GitHub issue gives a card without a key that issue's key; the syncs name their own (issue 5809)
    private static BoardCardUpsert Keyed(BoardCardUpsert upsert, BoardRow board, BoardCardRow? card) =>
        upsert.IssueKey is null && card?.IssueKey is null && !upsert.Synced && upsert.Source.Kind != BoardCardSource.Linear && GitHubIssueKey.InTitle(upsert.Title, board.Repo) is { } key
            ? upsert with { IssueKey = key }
            : upsert;

    // the live board, the id of the card the upsert lands on and that card (null when it adds one)
    private async ValueTask<Result<(BoardRow Board, BoardCardId Id, BoardCardRow? Card)>> Upserting(BoardCardUpsert upsert, CancellationToken cancellationToken)
    {
        var board = await Fresh<BoardRow>(ViewNames.Boards, upsert.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is not { Archived: false })
        {
            return board.IsError ? board.Error : SindriErrors.BoardNotFound.With($"No board {upsert.Board.Value} (sindri board list shows them)");
        }

        var standing = await BoardCardStanding.Of(views, upsert.Board, upsert.Source, upsert.IssueKey, cancellationToken).ConfigureAwait(false);
        if (standing.IsError)
        {
            return standing.Error;
        }

        var id = standing.Value;
        var card = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        if (card.Value is null && board.Value.Assignee is not null && !upsert.Synced)
        {
            return SindriErrors.InvalidInput.With("this board only holds your assigned Linear issues; add this card to a manual board");
        }

        return (board.Value, id, card.Value);
    }

    private async ValueTask<Result<IReadOnlyList<BoardCardHistoryRow>?>> CheckOptionalPrimaryPr(UpsertStep step, BoardCardRow? card, CancellationToken cancellationToken)
    {
        if (step.Upsert.PrimaryPr is not { } pr)
        {
            return Results.Success<IReadOnlyList<BoardCardHistoryRow>?>(value: null);
        }

        var candidate = card ?? new BoardCardRow(step.Id, step.Board.Id, string.Empty, step.Upsert.Title, step.Upsert.IssueKey, PrimaryPr: null, HandsOff: false, Version: 1, default, step.Upsert.Source);
        var free = await CheckPrimaryPrFree(candidate, pr, cancellationToken).ConfigureAwait(false);
        return free.IsError ? free.Error : Results.Success<IReadOnlyList<BoardCardHistoryRow>?>(free.Value);
    }

    private async ValueTask<Result<BoardCardWritten?>> WriteUpsert(UpsertStep step, BoardCardRow? card, CancellationToken cancellationToken)
    {
        if (card is null)
        {
            return await Add(step.Upsert, step.Id, step.Board, step.Grant, cancellationToken).ConfigureAwait(false);
        }

        // why: an agent or a workflow resends its card; that must not undo a rename (issue 6102). Linear owns the title of its issue, so its sync writes it
        var renamed = step.Upsert.Source.Kind == BoardCardSource.Linear
            ? Results.Success(value: false)
            : await BoardCardStanding.WasRenamed(views, card, cancellationToken).ConfigureAwait(false);
        if (renamed.IsError)
        {
            return renamed.Error;
        }

        return BoardCardRules.Update(card, renamed.Value ? card.Title : step.Upsert.Title, step.Upsert.IssueKey) is { } update
            ? await UpdateCard(card, update, step.Grant, cancellationToken).ConfigureAwait(false)
            : new BoardCardWritten(card, Sequence: null, Changed: false);
    }

    private readonly record struct UpsertStep(BoardCardUpsert Upsert, BoardCardId Id, BoardRow Board, LeaseGrant Grant);

    // keyed by the card's text and its latest history sequence (strictly monotonic), so toggling titles within one clock tick never collides
    private async ValueTask<Result<BoardCardWritten?>> UpdateCard(BoardCardRow card, BoardCardUpdated update, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var after = lines.Value.Count > 0 ? lines.Value.Max(static l => l.Sequence) : 0L;
        var entry = events.Entry(EventTypes.BoardCardUpdated, update, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{EventTypes.BoardCardUpdated}:{card.Id.Value}:{Hash(update.Title + "\n" + update.IssueKey)}:{after}"));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(card with { Title = update.Title, IssueKey = update.IssueKey, Version = update.Version, UpdatedAt = entry.Envelope.OccurredAt }, appended.Value.Sequence, Changed: true);
    }

    // the add is keyed by the card's id alone: a delivery that finds it recorded is null, so the caller reads the card that won and updates it
    private async ValueTask<Result<BoardCardWritten?>> Add(BoardCardUpsert upsert, BoardCardId id, BoardRow board, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var wanted = upsert.Column?.Trim();
        var column = board.Columns.FirstOrDefault(c => wanted is null || string.Equals(c, wanted, StringComparison.OrdinalIgnoreCase));
        if (column is null)
        {
            return SindriErrors.InvalidInput.With($"the board {board.Id.Value} has no column '{SafeText.Line(SafeText.Escape(wanted ?? string.Empty), 80)}' (its columns: {string.Join(", ", board.Columns)})");
        }

        var added = new BoardCardAdded(id, board.Id, column, upsert.Title, upsert.IssueKey, PrimaryPr: null, upsert.Source);
        var entry = events.Entry(EventTypes.BoardCardAdded, added, $"{EventTypes.BoardCardAdded}:{id.Value}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? Results.Success<BoardCardWritten?>(value: null)
            : new BoardCardWritten(new BoardCardRow(id, board.Id, column, upsert.Title, upsert.IssueKey, PrimaryPr: null, HandsOff: false, Version: 1, entry.Envelope.OccurredAt, upsert.Source),
                appended.Value.Sequence, Changed: true);
    }

    // waits for the views to hold every recorded event; answers immediately when they stall or rebuild
    private ValueTask<Result<Unit>> Ready(CancellationToken cancellationToken) =>
        ViewsReady.Wait(progress, ledger, "the card wasn't changed", cancellationToken);

    // waits for the views to hold every recorded event, then reads one row
    private async ValueTask<Result<TRow?>> Fresh<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class
    {
        var ready = await Ready(cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : await views.Get<TRow>(view, key, cancellationToken).ConfigureAwait(false);
    }

    // the card a write is about, once the views hold every recorded event: SND-CARD-404 for none, SND-CARD-409 when the caller saw another version
    private async ValueTask<Result<BoardCardRow>> Current(BoardCardId id, long? seen, CancellationToken cancellationToken)
    {
        var read = await Fresh<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } card)
        {
            return NoCard(id);
        }

        return seen is { } version && version != card.Version ? Stale(card, version) : card;
    }

    private string? Text(string? typed, int max) => BoardCardRules.Line(typed, max) is { } line ? BoardCardRules.Line(scrubber.Scrub(line), max) : null;

    // why: one key for every write that bumps the version, whatever its kind: a move, a hands-off flag, a reopen and a primary PR that read the same version can't all be recorded
    internal static string Versioned(BoardCardId card, long version) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"board.card:{card.Value}:v{version}");

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    private static Error NotRunning() => SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");

    private static Error NoCard(BoardCardId card) => SindriErrors.CardNotFound.With($"No card {card.Value} (sindri board show <board> lists a board's cards)");

    private static Error Stale(BoardCardRow card, long seen) =>
        SindriErrors.CardConflict.With(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The card {card.Id.Value} is at version {card.Version}, not {seen}. Read it again (sindri board card show {card.Id.Value}) and retry."));

    private static Error OffBoard(BoardCardId card) =>
        SindriErrors.CardConflict.With($"The card {card.Value} was removed from its board. Restore it first: sindri board card restore {card.Value}");

    private static Error Raced(BoardCardId card) => SindriErrors.CardConflict.With($"The card {card.Value} kept changing while this write read it. Retry.");
}
