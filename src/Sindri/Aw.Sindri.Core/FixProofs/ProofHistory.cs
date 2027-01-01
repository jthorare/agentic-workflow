namespace Aw.Sindri.Core.FixProofs;

/// <summary>Everything Sindri kept of a card's proofs.</summary>
/// <param name="Proofs">Every proof, the newest last.</param>
/// <param name="Starts">How often the check was started, whether a verdict came of it or not.</param>
public sealed record ProofHistory(IReadOnlyList<FixProof> Proofs, int Starts)
{
    /// <summary>Completed retries that reused an existing verdict.</summary>
    public int Reused { get; init; }

    /// <summary>The newest proof, or null.</summary>
    public FixProof? Newest => Proofs.Count == 0 ? null : Proofs[^1];
}
