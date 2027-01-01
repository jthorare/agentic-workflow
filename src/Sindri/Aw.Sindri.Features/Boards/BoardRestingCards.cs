using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which finished cards nobody needs on the board any more: nothing happened on the card for <see cref="Visible"/>, no agent works on it, a stored record says its PR closed,
/// and no failed run that started after the card was done waits to be seen. When one of these can't be told, the card waits.
/// </summary>
/// <param name="views">The cards' history and replies.</param>
/// <param name="pulls">Which PRs a stored record says closed.</param>
/// <param name="runs">Whether somebody saw a failed run.</param>
/// <param name="sessions">The agent sessions of the collector's latest pass.</param>
/// <param name="clock">Says how long nothing happened.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardRestingCards(IBoardViewReader views, IOpenPrIndex pulls, IWorkflowRunStore runs, ISessionSnapshot sessions, TimeProvider clock)
{
    /// <summary>How long a finished card stays after the last thing that happened on it: a day, so what finished overnight is still there in the morning.</summary>
    internal static readonly TimeSpan Visible = TimeSpan.FromHours(24);

    /// <summary>The cards of <paramref name="finished"/> that can go.</summary>
    /// <param name="finished">Cards in a finished column.</param>
    /// <param name="local">The session links.</param>
    /// <param name="ran">Every workflow run.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Their ids, or the error of a read.</returns>
    public async ValueTask<Result<IReadOnlySet<BoardCardId>>> Find(
        IReadOnlyList<BoardCardRow> finished, LocalWork local, IReadOnlyList<WorkflowRunRow> ran, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var before = now - Visible;
        // why: without a fresh pass nobody can say which cards an agent works on
        List<BoardCardRow> quiet = BoardWorkingSessions.Fresh(sessions.Current, now) is { } scan
            ? [.. finished.Where(c => c.UpdatedAt <= before && BoardWorkingSessions.On(c, local, scan).All(s => s.State == SessionState.Idle && s.Since <= before))]
            : [];
        var closed = await WithClosedPr(quiet, cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        var byCard = ran
            .Where(static r => !string.Equals(r.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
            .ToLookup(static r => CardBoundRun.CardOf(r.Trigger));
        var resting = new HashSet<BoardCardId>();
        foreach (var card in closed.Value)
        {
            var rests = await IsAtRest(card, [.. byCard[card.Id]], before, cancellationToken).ConfigureAwait(false);
            if (rests.IsError)
            {
                return rests.Error;
            }

            if (rests.Value)
            {
                _ = resting.Add(card.Id);
            }
        }

        return Results.Success<IReadOnlySet<BoardCardId>>(resting);
    }

    // why: no stored record is "not known", never "closed": without its card an open PR comes back as a PR-only card
    private async ValueTask<Result<List<BoardCardRow>>> WithClosedPr(List<BoardCardRow> cards, CancellationToken cancellationToken)
    {
        string[] prs = [.. cards.Select(static c => c.PrimaryPr).OfType<string>().Select(BoardSessionScope.NormalPr).Distinct(StringComparer.Ordinal)];
        if (prs.Length == 0)
        {
            return cards;
        }

        var closed = await pulls.Closed(prs, cancellationToken).ConfigureAwait(false);
        return closed.IsError ? closed.Error : cards.Where(c => c.PrimaryPr is not { } pr || closed.Value?.ContainsKey(BoardSessionScope.NormalPr(pr)) == true).ToList();
    }

    private async ValueTask<Result<bool>> IsAtRest(BoardCardRow card, List<WorkflowRunRow> ran, DateTimeOffset before, CancellationToken cancellationToken)
    {
        if (ran.Exists(r => (r.EndedAt ?? r.StartedAt) > before))
        {
            return false;
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        if (BoardDoneColumn.Since(card, lines.Value) is not { } since || lines.Value.Any(l => l.At > before))
        {
            return false;
        }

        var replies = await views.Where<BoardCardReplyRow>(ViewNames.BoardCardReplies, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (replies.IsError)
        {
            return replies.Error;
        }

        var failed = RunWords.Of(WorkflowRunStatus.Failed);
        return replies.Value.Any(r => r.At > before)
            ? false
            : await NobodyWaits(ran.Where(r => r.StartedAt >= since && string.Equals(r.Status, failed, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    // false when one of the failed runs was not seen yet
    private async ValueTask<Result<bool>> NobodyWaits(IEnumerable<WorkflowRunRow> failed, CancellationToken cancellationToken)
    {
        foreach (var row in failed)
        {
            var run = await runs.Get(row.Id, cancellationToken).ConfigureAwait(false);
            if (run.IsError)
            {
                if (string.Equals(run.Error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal))
                {
                    continue;   // a run the store no longer holds is on nobody's list
                }

                return run.Error;
            }

            if (run.Value.SeenAt is null)
            {
                return false;
            }
        }

        return true;
    }
}
