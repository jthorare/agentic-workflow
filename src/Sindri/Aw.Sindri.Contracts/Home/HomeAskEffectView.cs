namespace Aw.Sindri.Contracts.Home;

/// <summary>What one action on a decision would do.</summary>
public sealed record HomeAskEffectView(string Action, string? Option, string Effect);
