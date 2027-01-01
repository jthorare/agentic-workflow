using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>Who gets the free slots: the cards in the order they wait. A card held by its board's own limit holds back no card of another board.</summary>
internal static class AgentWipPlan
{
    /// <summary>What holds <paramref name="card"/> back, after the cards before it took their slots.</summary>
    /// <param name="queue">The waiting cards, first come first.</param>
    /// <param name="card">The card that asks. It is in the queue.</param>
    /// <param name="taken">What is taken now.</param>
    /// <param name="limits">The limits of the whole computer; each waiting card brings its own board's.</param>
    internal static AgentWipStop Of(IReadOnlyList<AgentWipWaiting> queue, BoardCardId card, AgentWipTaken taken, AgentWipLimits limits)
    {
        var onBoard = new Dictionary<BoardId, int>(taken.Working);
        var all = taken.Working.Values.Sum();
        var open = taken.Open;
        foreach (var next in queue)
        {
            var here = onBoard.GetValueOrDefault(next.Board);
            var stop = here >= next.BoardLimit ? AgentWipStop.Board
                : all >= limits.Host ? AgentWipStop.Host
                : open >= limits.Open ? AgentWipStop.Open : AgentWipStop.None;
            if (next.Card == card)
            {
                return stop;
            }

            if (stop == AgentWipStop.None)
            {
                onBoard[next.Board] = here + 1;
                all++;
                open++;
            }
        }

        return AgentWipStop.None;
    }
}
