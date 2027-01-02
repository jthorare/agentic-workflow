namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One run of the check.</summary>
/// <param name="Side">The commit it ran on.</param>
/// <param name="Number">Which run on that commit, from 1.</param>
/// <param name="Answer">What it says.</param>
/// <param name="Reason">Why it failed or says nothing; null when it passed.</param>
public sealed record ProofRun(ProofSide Side, int Number, ProofAnswer Answer, string? Reason);
