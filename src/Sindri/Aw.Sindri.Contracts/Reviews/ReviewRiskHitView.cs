namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One risky path the PR touches and why it is risky.</summary>
public sealed record ReviewRiskHitView(string Path, string Why, string Source);
