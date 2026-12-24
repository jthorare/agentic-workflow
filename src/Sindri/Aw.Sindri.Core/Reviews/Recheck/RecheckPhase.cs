namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>Where a key's current generation stands.</summary>
public enum RecheckPhase
{
    /// <summary>No read is scheduled or running.</summary>
    Idle = 1,

    /// <summary>A read is scheduled and not started: new deliveries join it.</summary>
    Pending = 2,

    /// <summary>A read is collecting pages: a new delivery queues one more read.</summary>
    Collecting = 3,
}
