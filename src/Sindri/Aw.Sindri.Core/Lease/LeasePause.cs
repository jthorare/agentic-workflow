namespace Aw.Sindri.Core.Lease;

/// <summary>A stretch in which this process saved nothing: its grant had run out, because the ledger was too busy to renew it.</summary>
/// <param name="expired">The grant that ran out.</param>
/// <param name="from">When the writes were paused.</param>
/// <param name="until">When they went on under a new epoch; null while the pause lasts.</param>
public sealed class LeasePause(LeaseGrant expired, DateTimeOffset from, DateTimeOffset? until)
{
    /// <summary>The grant that ran out.</summary>
    public LeaseGrant Expired { get; } = expired;

    /// <summary>When the writes were paused.</summary>
    public DateTimeOffset From { get; } = from;

    /// <summary>When they went on under a new epoch; null while the pause lasts.</summary>
    public DateTimeOffset? Until { get; } = until;
}
