using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>What the runs found.</summary>
/// <param name="Proof">The proof as Sindri keeps it.</param>
public sealed record ProveFixResult(FixProof Proof);
