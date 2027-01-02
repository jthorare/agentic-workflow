namespace Aw.Sindri.Core.FixProofs;

/// <summary>What a passing proof command says.</summary>
/// <param name="Outcomes">One to eight comparisons, at least one of them objective.</param>
/// <param name="NeedsSubjective">True when a person must still look at the result.</param>
public sealed record ProofPackContent(IReadOnlyList<ProofOutcome> Outcomes, bool NeedsSubjective)
{
    /// <summary>The screens the command looked at.</summary>
    public IReadOnlyList<ProofVisualReport> Visuals { get; init; } = [];
}
