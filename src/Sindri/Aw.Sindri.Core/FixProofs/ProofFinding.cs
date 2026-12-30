namespace Aw.Sindri.Core.FixProofs;

/// <summary>A verdict with its reason.</summary>
/// <param name="Verdict">The verdict.</param>
/// <param name="Reason">What it rests on, in one sentence.</param>
public sealed record ProofFinding(ProofVerdict Verdict, string Reason);
