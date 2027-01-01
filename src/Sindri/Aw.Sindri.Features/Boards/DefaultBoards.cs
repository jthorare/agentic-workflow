using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Makes the default board of each repo of the live profile the first time the boards are read (issue 5044): a repo whose origin is 'owner/name' and that no board reads gets
/// one 'board.created', keyed by the board's id (<see cref="DefaultBoard.IdOf"/>), so a second read, two reads at once and a restart all record it once. A repo any board already
/// reads gets none, and neither does a checkout with no usable origin. Nothing is made while this process holds no lease (the record is refused) or while the views rebuild, stall or start, because the
/// boards read then may be partial. A failed append is left for the next read: the read itself never fails here.
/// </summary>
/// <param name="repos">The live profile's repos.</param>
/// <param name="writer">Records the boards.</param>
/// <param name="status">Whether the views can be trusted.</param>
/// <param name="seen">The recorded boards the views don't hold yet.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class DefaultBoards(BoardRepos repos, BoardWriter writer, IProjectorStatus status, DefaultBoardsSeen seen)
{
    /// <summary>Records the default boards that are missing.</summary>
    /// <param name="boards">The boards of the views.</param>
    /// <param name="cancellationToken">Cancels the reads and the appends.</param>
    /// <returns>The recorded boards the views don't hold yet, for the read to show.</returns>
    public async ValueTask<IReadOnlyList<BoardRow>> Ensure(IReadOnlyList<BoardRow> boards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(boards);
        if (status.Current is not { Rebuilding: false, Stalled: false, Starting: false })
        {
            return seen.Waiting(boards);
        }

        var read = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return seen.Waiting(boards);
        }

        foreach (var repo in read.Value.Select(static r => r.Repo).OfType<string>())
        {
            await Make(repo, boards, cancellationToken).ConfigureAwait(false);
        }

        return seen.Waiting(boards);
    }

    // one repo's default board, unless a board of the views or one recorded a moment ago reads the repo already
    private async ValueTask Make(string repo, IReadOnlyList<BoardRow> boards, CancellationToken cancellationToken)
    {
        if (boards.Concat(seen.Waiting(boards)).Any(b => DefaultBoard.Reads(b, repo)))
        {
            return;
        }

        var recorded = await writer.Record(DefaultBoard.For(repo), cancellationToken).ConfigureAwait(false);
        if (recorded.IsSuccess)
        {
            seen.Wait(recorded.Value.Board);
        }
    }
}
