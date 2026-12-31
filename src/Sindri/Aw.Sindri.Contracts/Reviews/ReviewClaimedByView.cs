namespace Aw.Sindri.Contracts.Reviews;

/// <summary>Another PR that claims an item: "claimed by #2060, merged".</summary>
public sealed record ReviewClaimedByView(int Number, bool Merged, string Text);
