using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>The ledger entry that commits a staged proof. Append receives only the scrubbed proof.</summary>
public sealed record ProofCommit(string Key, Func<FixProof, CancellationToken, ValueTask<Result<Unit>>> Append);
