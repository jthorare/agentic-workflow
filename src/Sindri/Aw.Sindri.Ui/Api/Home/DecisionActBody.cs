namespace Aw.Sindri.Ui.Api.Home;

/// <summary>The body of POST /sindri/home/rows/{id}/act.</summary>
internal sealed record DecisionActBody(string Action, HomeAskExpectView Expect, string? Choice = null, string? Text = null, DateTimeOffset? Until = null);
