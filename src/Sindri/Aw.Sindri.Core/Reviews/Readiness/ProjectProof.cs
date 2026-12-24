namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>A project revision's proof for one target.</summary>
/// <param name="ScopeDigest">sha256 of the original frozen scope.</param>
/// <param name="AmendmentDigest">sha256 of the effective scope after approved amendments.</param>
/// <param name="Requirements">One entry per requirement of the scope.</param>
public sealed record ProjectProof(string ScopeDigest, string AmendmentDigest, IReadOnlyList<RequirementProof> Requirements);
