namespace Aw.Sindri.Core.FixProofs;

/// <summary>One value that one run of a benchmark printed.</summary>
/// <param name="Metric">The value's name.</param>
/// <param name="Value">The value.</param>
/// <param name="LowerIsBetter">Whether a smaller value is the better one.</param>
/// <param name="Unit">Its unit, or null.</param>
/// <param name="Headline">What it is, in words.</param>
public sealed record ProofBenchmarkSample(string Metric, double Value, bool LowerIsBetter, string? Unit, string Headline);
