using Aw.Kernel;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>One attempt to prove a card with its board's command.</summary>
/// <param name="Made">The proof, or why there is none.</param>
/// <param name="Ran">How the command ended, or null when it did not run to its end.</param>
internal sealed record ProofAttempt(Result<ProveFixResult> Made, ProofCommandRun? Ran = null);
