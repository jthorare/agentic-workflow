namespace Aw.Sindri.Ui.Api.Home;

/// <summary>The versions of what was read; an act sends them back, so a newer question, evidence or card refuses it.</summary>
internal sealed record HomeAskExpectView(string Ask, string Evidence, string? Card);
