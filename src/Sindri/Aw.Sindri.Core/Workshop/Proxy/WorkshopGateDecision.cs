namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Outcome returned by <see cref="IWorkshopRequestGate"/> for a forwarded request.</summary>
/// <param name="Action">The chaos action to apply.</param>
/// <param name="Delay">Delay duration for <see cref="WorkshopRequestGateAction.Delay"/> or between duplicates.</param>
/// <param name="HoldUntilUtc">Target UTC instant for <see cref="WorkshopRequestGateAction.HoldUntil"/>.</param>
/// <param name="DuplicateCount">Total upstream dispatches for <see cref="WorkshopRequestGateAction.Duplicate"/>.</param>
public sealed record WorkshopGateDecision(
    WorkshopRequestGateAction Action,
    TimeSpan Delay = default,
    DateTimeOffset? HoldUntilUtc = null,
    int DuplicateCount = 1)
{
    /// <summary>Forwards the request normally.</summary>
    /// <returns>An allow decision.</returns>
    public static WorkshopGateDecision Allow() => new(WorkshopRequestGateAction.Allow);

    /// <summary>Holds the request until <paramref name="untilUtc"/>.</summary>
    /// <param name="untilUtc">UTC timestamp when forwarding resumes.</param>
    /// <returns>A hold-until decision.</returns>
    public static WorkshopGateDecision HoldUntil(DateTimeOffset untilUtc) => new(WorkshopRequestGateAction.HoldUntil, HoldUntilUtc: untilUtc);

    /// <summary>Delays the request by <paramref name="delay"/>.</summary>
    /// <param name="delay">Delay before forwarding.</param>
    /// <returns>A delay decision.</returns>
    public static WorkshopGateDecision WithDelay(TimeSpan delay) => new(WorkshopRequestGateAction.Delay, Delay: delay);

    /// <summary>Drops the request without contacting the upstream server.</summary>
    /// <returns>A drop decision.</returns>
    public static WorkshopGateDecision Drop() => new(WorkshopRequestGateAction.Drop);

    /// <summary>Dispatches the request upstream <paramref name="count"/> times (at least 2).</summary>
    /// <param name="count">Total upstream request count.</param>
    /// <param name="delay">Optional delay between duplicate dispatches.</param>
    /// <returns>A duplicate decision.</returns>
    public static WorkshopGateDecision Duplicate(int count = 2, TimeSpan delay = default) =>
        new(WorkshopRequestGateAction.Duplicate, Delay: delay, DuplicateCount: count < 2 ? 2 : count);
}
