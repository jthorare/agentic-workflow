namespace Aw.Sindri.Contracts.Home;

/// <summary>What an act on a decision did.</summary>
public sealed record DecisionActedView(string Id, string Action, string Effect, HomeAskTargetView Target, string? Answer, DateTimeOffset? Until);
