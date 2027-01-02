namespace Aw.Sindri.Contracts.Home;

/// <summary>The body of POST /sindri/home/rows/{id}/act.</summary>
public sealed record DecisionActBody(string Action, HomeAskExpectView Expect, string? Choice = null, string? Text = null, DateTimeOffset? Until = null);
