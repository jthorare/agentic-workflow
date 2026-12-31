namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One Covers: ref of the PR and whether it resolves.</summary>
public sealed record ReviewClaimView(string Ref, string State, string? Error);
