namespace Aw.Sindri.Ui.Api.Home;

/// <summary>What an act on a decision did.</summary>
internal sealed record DecisionActedView(string Id, string Action, string Effect, HomeAskTargetView Target, string? Answer, DateTimeOffset? Until);
