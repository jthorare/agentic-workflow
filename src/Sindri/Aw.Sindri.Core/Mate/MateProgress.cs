namespace Aw.Sindri.Core.Mate;

/// <summary>Where the Mate watch stands in the ledger (issue 5730): ack &lt; offered &lt;= cutoff &lt;= head.</summary>
/// <param name="Ack">The last sequence a re-arm acknowledged.</param>
/// <param name="Offered">The cursor of the batch sent and not yet acknowledged, or null.</param>
/// <param name="Cutoff">The sequence the pending batches were classified up to, or null when none is pending.</param>
public sealed record MateProgress(long Ack, long? Offered = null, long? Cutoff = null)
{
    /// <summary>Whether this progress can belong to a ledger with this head.</summary>
    /// <param name="head">The ledger's last sequence.</param>
    /// <returns>False for damaged or foreign progress.</returns>
    public bool Holds(long head) =>
        Ack >= 0 && Ack <= head
        && (Cutoff is not { } cutoff || (cutoff > Ack && cutoff <= head))
        && (Offered is not { } offered || (offered > Ack && offered <= (Cutoff ?? 0)));

    /// <summary>This progress after a re-arm with the offered cursor.</summary>
    /// <returns>The offered cursor acknowledged; unchanged when nothing is offered.</returns>
    public MateProgress Acknowledge() => Offered is { } offered ? new MateProgress(offered, Cutoff: Cutoff > offered ? Cutoff : null) : this;
}
