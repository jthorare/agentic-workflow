namespace Aw.Sindri.Core.FixProofs;

/// <summary>The samples of a benchmark that ran on the base and on the head in turn: a list for each run.</summary>
/// <param name="Base">The runs on the commit that the change started from.</param>
/// <param name="Head">The runs on the change.</param>
public sealed record PairedBenchmarkRun(IReadOnlyList<IReadOnlyList<ProofBenchmarkSample>> Base, IReadOnlyList<IReadOnlyList<ProofBenchmarkSample>> Head);
