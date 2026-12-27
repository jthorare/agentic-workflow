namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>A card whose own agent asks at a permission or input prompt.</summary>
/// <param name="Card">The card.</param>
/// <param name="Since">When the agent began to ask.</param>
public sealed record AskingCard(WaitingCard Card, DateTimeOffset Since);
