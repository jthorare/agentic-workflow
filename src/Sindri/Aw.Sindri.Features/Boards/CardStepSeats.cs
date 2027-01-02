using System.Collections.Concurrent;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The launch that has, or is waited for in, each card's seat since a step asked for it. It covers the time in which that launch is in no view yet. One per
/// process: after a restart the step asks again.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class CardStepSeats(TimeProvider? clock = null)
{
    internal TimeProvider Clock { get; } = clock ?? TimeProvider.System;

    private readonly ConcurrentDictionary<BoardCardId, (LaunchId Launch, WorkflowRunId Run)> _seats = new();

    internal void Take(BoardCardId card, LaunchId launch, WorkflowRunId run) => _seats[card] = (launch, run);

    internal void Release(LaunchId launch)
    {
        Passed(launch);
        foreach (var seat in _seats.Where(s => s.Value.Launch == launch))
        {
            _ = _seats.TryRemove(seat);
        }
    }

    internal (LaunchId Launch, WorkflowRunId Run)? Of(BoardCardId card) => _seats.TryGetValue(card, out var seat) ? seat : null;

    // why: a step's last claim is at most 30 s old while it waits; this only drops a wait that ended with nobody saying so
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(90);
    private readonly ConcurrentDictionary<LaunchId, (WorkflowRunId Run, BoardCardSeatWait Wait, DateTimeOffset Seen)> _waits = new();

    internal void Waits(LaunchId step, WorkflowRunId run, string reason)
    {
        var now = Clock.GetUtcNow();
        _ = _waits.AddOrUpdate(
            step,
            static (_, told) => (told.run, new(told.reason, told.now), told.now),
            static (_, was, told) => (told.run, new(told.reason, told.now - was.Seen <= _fresh ? was.Wait.Since : told.now), told.now),
            (run, reason, now));
    }

    internal void Passed(LaunchId step) => _ = _waits.TryRemove(step, out _);

    // why: a card shows one reason, the one of the step that has waited longest
    internal BoardCardSeatWait? WaitOf(WorkflowRunId run)
    {
        var now = Clock.GetUtcNow();
        return _waits.Values.Where(w => w.Run == run && now - w.Seen <= _fresh).Select(static w => w.Wait).MinBy(static w => w.Since);
    }
}
