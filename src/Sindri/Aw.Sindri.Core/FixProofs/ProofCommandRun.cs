namespace Aw.Sindri.Core.FixProofs;

/// <summary>How a board's proof command ended.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Stdout">The end of what it printed.</param>
/// <param name="Stderr">The end of what it complained about, scrubbed and with its control characters made visible; it may have several lines.</param>
/// <param name="Pack">The pack it wrote, or null when it wrote none or its mode prints outcomes instead.</param>
/// <param name="Pictures">The before and after pictures it wrote.</param>
public sealed record ProofCommandRun(
    int ExitCode, string Stdout, string Stderr,
    ReadOnlyMemory<byte>? Pack, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> Pictures)
{
    /// <summary>The samples of a benchmark that ran on both sides; null for every other command.</summary>
    public PairedBenchmarkRun? Benchmark { get; init; }

    /// <summary>Whether the pull request changes the benchmark's own file, so the base's version ran.</summary>
    public bool RunnerChanged { get; init; }

    /// <summary>The pictures of single screens, by side and screen name.</summary>
    public IReadOnlyDictionary<(ProofSide Side, string Key), ReadOnlyMemory<byte>> Visuals { get; init; } =
        new Dictionary<(ProofSide, string), ReadOnlyMemory<byte>>();
}
