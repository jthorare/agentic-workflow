namespace Aw.Sindri.Core.Evolve;

/// <summary>What the canary saw so far: eligible runs and confirmed corrections on the candidate, the same on the pinned revision, and any safety violation.</summary>
/// <param name="EligibleRuns">Eligible runs on the candidate revision.</param>
/// <param name="Corrections">Confirmed corrections in those runs.</param>
/// <param name="BaselineRuns">Eligible runs on the pinned revision.</param>
/// <param name="BaselineCorrections">Confirmed corrections in those runs.</param>
/// <param name="SafetyViolation">True when any run broke a safety rule (readiness, privacy or write).</param>
internal sealed record CanaryWindow(int EligibleRuns, int Corrections, int BaselineRuns, int BaselineCorrections, bool SafetyViolation);
