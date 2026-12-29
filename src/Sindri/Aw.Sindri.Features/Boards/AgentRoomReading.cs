using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.Boards;

/// <summary>What is known about the usage one agent has left (issue 5696).</summary>
/// <param name="Room">Whether it has usage left.</param>
/// <param name="ResetsAt">When the window with the least left starts over; null when nothing says it.</param>
/// <param name="PercentLeft">The share left in that window, 0 to 100; null when nothing says it.</param>
/// <param name="ObservedAt">When that was seen; null when nothing is known.</param>
internal sealed record AgentRoomReading(AgentRoom Room, DateTimeOffset? ResetsAt = null, double? PercentLeft = null, DateTimeOffset? ObservedAt = null)
{
    /// <summary>At this share left, or less, an agent is <see cref="AgentRoom.Low"/>.</summary>
    internal const double LowPercentLeft = 10;

    /// <summary>Nothing is known.</summary>
    internal static AgentRoomReading Unknown { get; } = new(AgentRoom.Unknown);

    /// <summary>Joins a provider's figure with the last time one of the agent's sessions stopped on its limit.</summary>
    /// <param name="limit">The figure; null for an agent with no reader.</param>
    /// <param name="stoppedAt">When a session stopped on the limit; null when none did.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The reading.</returns>
    internal static AgentRoomReading Of(ProviderUsageLimit? limit, DateTimeOffset? stoppedAt, DateTimeOffset now)
    {
        var figure = Figure(limit, now);

        // why: a figure that is used up knows its reset; the stop doesn't
        return stoppedAt is { } at && figure.Room != AgentRoom.Out && (figure.ObservedAt is not { } seen || at > seen)
            ? new AgentRoomReading(AgentRoom.Out, ObservedAt: at)
            : figure;
    }

    private static AgentRoomReading Figure(ProviderUsageLimit? limit, DateTimeOffset now)
    {
        // why: a window past its reset has started over and nothing has read it since; two that are used up last until the later reset
        var tightest = limit?.Windows.Where(w => w.UsedPct is not null && !(w.ResetsAt <= now))
            .OrderByDescending(static w => Math.Min(w.UsedPct ?? 0, 100)).ThenByDescending(static w => w.ResetsAt ?? DateTimeOffset.MaxValue).FirstOrDefault();
        if (limit is not { State: UsageLimitState.Ok } || tightest is not { UsedPct: { } used })
        {
            return Unknown;
        }

        var left = Math.Clamp(100 - used, 0, 100);
        var room = left switch
        {
            <= 0 => AgentRoom.Out,
            <= LowPercentLeft => AgentRoom.Low,
            _ => AgentRoom.Yes,
        };
        return new AgentRoomReading(room, tightest.ResetsAt, left, limit.ObservedAt);
    }
}
