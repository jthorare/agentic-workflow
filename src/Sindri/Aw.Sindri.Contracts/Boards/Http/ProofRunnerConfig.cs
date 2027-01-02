namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>An owner-pinned executable followed by its literal arguments. The runner never joins them into a shell command.</summary>
public sealed record ProofRunnerConfig(IReadOnlyList<string> Command, ProofRunnerMode Mode, int TimeoutSeconds = 300,
    bool NeedsSubjective = false, IReadOnlyList<string>? AllowedEnvKeys = null)
{
    /// <summary>How a paired benchmark is measured; null takes the defaults.</summary>
    public ProofBenchmarkConfig? Benchmark { get; init; }

    /// <summary>What a card without a policy of its own has to show; null lets the mode decide.</summary>
    public ProofPolicyMode? DefaultPolicy { get; init; }

    /// <inheritdoc />
    public override string ToString() => "ProofRunnerConfig(hidden)";
}
