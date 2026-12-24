using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Everything one readiness decision is made from. A read that failed is carried as its error, and holds.</summary>
/// <param name="Policy">The policy, or the error reading it.</param>
/// <param name="Observation">The forge reading.</param>
/// <param name="DiffDigest">sha256 of the diff (every changed file with its patch), or null when it couldn't be read whole.</param>
/// <param name="Receipt">The newest independent review receipt, null for none, or the error reading it.</param>
/// <param name="Proof">The project proof, or the error reading it.</param>
/// <param name="At">When the decision is made.</param>
public sealed record ReadinessInputs(Result<ReadinessPolicy> Policy, ObservedPull Observation, string? DiffDigest, Result<ReviewReceipt?> Receipt, Result<ProjectProof> Proof, DateTimeOffset At);
