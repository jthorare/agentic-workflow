namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>An owner-pinned executable followed by its literal arguments. The runner never joins them into a shell command.</summary>
public sealed record ProofRunnerConfig(IReadOnlyList<string> Command, ProofRunnerMode Mode, int TimeoutSeconds = 300,
    bool NeedsSubjective = false, IReadOnlyList<string>? AllowedEnvKeys = null)
{
    /// <inheritdoc />
    public override string ToString() => "ProofRunnerConfig(hidden)";
}
