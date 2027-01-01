using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>Who gets the free slots: the cards in the order they wait. A card held by its board's own limit holds back no card of another board.</summary>
internal static class AgentWipPlan
{
    /// <summary>What holds <paramref name="card"/> back, after the cards before it took their slots.</summary>
    /// <param name="queue">The waiting cards, first come first.</param>
    /// <param name="card">The card that asks. It is in the queue.</param>
    /// <param name="taken">The slots taken on each board.</param>
    /// <param name="host">The limit of the whole computer, or null.</param>
    internal static AgentWipStop Of(IReadOnlyList<AgentWipWaiting> queue, BoardCardId card, IReadOnlyDictionary<BoardId, int> taken, int? host)
    {
        var onBoard = new Dictionary<BoardId, int>(taken);
        var all = taken.Values.Sum();
        foreach (var next in queue)
        {
            var here = onBoard.GetValueOrDefault(next.Board);
            var stop = here >= next.BoardLimit ? AgentWipStop.Board : all >= host ? AgentWipStop.Host : AgentWipStop.None;
            if (next.Card == card)
            {
                return stop;
            }

            if (stop == AgentWipStop.None)
            {
                onBoard[next.Board] = here + 1;
                all++;
            }
        }

        return AgentWipStop.None;
    }
}
