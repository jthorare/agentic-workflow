using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>The ledger entry that commits a staged proof. Append receives only the scrubbed proof.</summary>
public sealed record ProofCommit(string Key, Func<FixProof, CancellationToken, ValueTask<Result<Unit>>> Append)
{
    /// <summary>Validate the run against the current check and count the retry without republishing an identical proof.</summary>
    public bool Reuse { get; init; }

    /// <summary>The pictures of the proof's screens, by side and screen name. They are published with the proof.</summary>
    public IReadOnlyDictionary<(ProofSide Side, string Key), ReadOnlyMemory<byte>>? Visuals { get; init; }
}
