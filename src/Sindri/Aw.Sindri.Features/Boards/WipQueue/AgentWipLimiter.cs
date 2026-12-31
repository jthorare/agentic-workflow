using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>
/// The gate before a column starts a card's agent: the profile's 'boards.maxConcurrentAgents' for the whole computer, and the board's own limit on top of it.
/// Without a limit it reads nothing more and lets every card through.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class AgentWipLimiter(AgentWipQueue queue, IRunningCardAgents running, IApprovedProfile profiles, IViewReader views)
{
    /// <summary>Whether the card's agent may start now. When not, the card is in the queue and asks again.</summary>
    /// <param name="card">The card.</param>
    /// <param name="since">When its line was kept; null for a line that comes now.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<bool>> Enter(BoardCardRow card, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var profile = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var board = profile.IsError ? profile.Error : await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var host = Limit(profile.Value?.Profile.Boards?.MaxConcurrentAgents);
        var own = Limit(board.Value?.MaxConcurrentAgents);
        if (host is null && own is null)
        {
            queue.Leave(card.Id);
            return true;
        }

        await queue.Turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Take(card, (host, own), since, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = queue.Turn.Release();
        }
    }

    // the caller holds the turn
    private async ValueTask<Result<bool>> Take(BoardCardRow card, (int? Host, int? Own) limit, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var waiting = queue.Ask(card, limit.Own, since);
        var agents = await Agents(cancellationToken).ConfigureAwait(false);
        if (agents.IsError)
        {
            return agents.Error;
        }

        var stop = AgentWipPlan.Of(waiting, card.Id, queue.Taken(agents.Value), limit.Host);
        if (stop != AgentWipStop.None)
        {
            queue.Hold(card.Id, stop);
            return false;
        }

        queue.Give(card);
        return true;
    }

    private async ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Agents(CancellationToken cancellationToken)
    {
        if (queue.Seen is { } seen)
        {
            return Results.Success(seen);
        }

        var read = await running.Read(queue.Oldest, cancellationToken).ConfigureAwait(false);
        if (read.IsSuccess)
        {
            queue.See(read.Value);
        }

        return read;
    }

    /// <summary>The start came to nothing, so its slot is free at once.</summary>
    internal void Back(BoardCardId card) => queue.Back(card);

    private static int? Limit(int? configured) => configured is > 0 ? configured : null;
}
