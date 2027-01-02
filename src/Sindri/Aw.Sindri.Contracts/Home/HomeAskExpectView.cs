namespace Aw.Sindri.Contracts.Home;

/// <summary>The versions of what was read; an act sends them back, so a newer question, evidence or card refuses it.</summary>
public sealed record HomeAskExpectView(string Ask, string Evidence, string? Card);
