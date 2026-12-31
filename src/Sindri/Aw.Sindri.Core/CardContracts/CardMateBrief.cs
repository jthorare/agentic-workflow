namespace Aw.Sindri.Core.CardContracts;

/// <summary>How a card's Mate starts.</summary>
/// <param name="Instructions">The standing instructions.</param>
/// <param name="FirstLine">The first message.</param>
/// <param name="Tools">The Sindri tools it gets.</param>
/// <param name="Worktree">The repo folder it works in; null takes the card's saved branch.</param>
/// <param name="AllowPush">Whether it may push.</param>
/// <param name="Provider">The agent to start; null takes the server's choice.</param>
/// <param name="Model">The model; null takes the agent's own.</param>
public sealed record CardMateBrief(string Instructions, string FirstLine, IReadOnlyList<string> Tools, string? Worktree, bool AllowPush, string? Provider, string? Model);
