using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Makes the default board of each repo of the live profile the first time the boards are read (issue 5044): a repo whose origin is 'owner/name' and that no board reads gets
/// one 'board.created', keyed by the board's id (<see cref="DefaultBoard.IdOf"/>), so a second read, two reads at once and a restart all record it once. A repo any board already
/// reads gets none, and neither does a checkout with no usable origin. Nothing is made while this process holds no lease or while the views rebuild, stall or start, because the
/// boards read then may be partial. A failed append is left for the next read: the read itself never fails here.
/// </summary>
/// <param name="approvals">The live profile's repos.</param>
/// <param name="tree">Reads a checkout's origin.</param>
/// <param name="ledger">Records the boards.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="status">Whether the views can be trusted.</param>
/// <param name="clock">The read time.</param>
/// <param name="seen">What this process knows already.</param>
internal sealed class DefaultBoards(IApprovedProfile approvals, IRepoScanTree tree, ILedgerStore ledger, HeldLease held, EventFactory events, IProjectorStatus status, TimeProvider clock, DefaultBoardsSeen seen)
{
    /// <summary>Records the default boards that are missing.</summary>
    /// <param name="boards">The boards of the views.</param>
    /// <param name="cancellationToken">Cancels the reads and the appends.</param>
    /// <returns>The recorded boards the views don't hold yet, for the read to show.</returns>
    public async ValueTask<IReadOnlyList<BoardRow>> Ensure(IReadOnlyList<BoardRow> boards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(boards);
        var views = status.Current;
        if (held.Current is not { } grant || views.Rebuilding || views.Stalled || views.Starting)
        {
            return seen.Waiting(boards);
        }

        var profile = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        var known = seen.Waiting(boards);
        IReadOnlyList<RepoEntry> repos = profile.IsError ? [] : profile.Value?.Profile.Repos ?? [];
        foreach (var checkout in repos)
        {
            var now = clock.GetUtcNow();
            if (await Repo(checkout.Path, now, cancellationToken).ConfigureAwait(false) is not { } repo || boards.Concat(known).Any(b => DefaultBoard.Reads(b, repo)))
            {
                continue;
            }

            var created = DefaultBoard.For(repo);
            var appended = await ledger.Append(events.Entry(EventTypes.BoardCreated, created, $"{EventTypes.BoardCreated}:{created.Board.Value}"), grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsSuccess)
            {
                seen.Wait(new BoardRow(created.Board, created.Name, created.Columns, created.Repo, now));
                known = seen.Waiting(boards);
            }
        }

        return known;
    }

    // the checkout's 'owner/name' from its origin; git is asked once per checkout
    private async ValueTask<string?> Repo(string checkout, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (seen.Knows(checkout, now, out var repo))
        {
            return repo;
        }

        repo = RepoScanRules.Origin(await tree.Origin(checkout, cancellationToken).ConfigureAwait(false))?.Slug;
        seen.Learn(checkout, repo, now);
        return repo;
    }
}
