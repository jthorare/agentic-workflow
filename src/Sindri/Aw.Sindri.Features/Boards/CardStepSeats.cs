using Aw.Sindri.Core.Boards;
using System.Collections.Concurrent;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The launch that has, or is waited for in, each card's seat since a step asked for it. It covers the time in which that launch is in no view yet. One per
/// process: after a restart the step asks again.
/// </summary>
internal sealed class CardStepSeats(TimeProvider? clock = null)
{
    internal TimeProvider Clock { get; } = clock ?? TimeProvider.System;

    private readonly ConcurrentDictionary<BoardCardId, (LaunchId Launch, WorkflowRunId Run)> _seats = new();

    internal void Take(BoardCardId card, LaunchId launch, WorkflowRunId run) => _seats[card] = (launch, run);

    internal void Release(LaunchId launch)
    {
        foreach (var seat in _seats.Where(s => s.Value.Launch == launch))
        {
            _ = _seats.TryRemove(seat);
        }
    }

    internal (LaunchId Launch, WorkflowRunId Run)? Of(BoardCardId card) => _seats.TryGetValue(card, out var seat) ? seat : null;

    internal void Waits(LaunchId step, WorkflowRunId run, string reason) => throw new NotSupportedException();

    internal void Passed(LaunchId step) => throw new NotSupportedException();

    internal BoardCardSeatWait? WaitOf(WorkflowRunId run) => throw new NotSupportedException();
}
