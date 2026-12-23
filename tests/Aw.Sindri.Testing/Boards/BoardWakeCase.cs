namespace Aw.Sindri.Testing.Boards;

/// <summary>One red pull request for <see cref="BoardWakePortContract"/>.</summary>
/// <param name="HasCard">Whether a card holds the pull request.</param>
/// <param name="HandsOff">Whether that card is hands-off.</param>
/// <param name="AgentRunning">Whether an agent of that card is running.</param>
public sealed record BoardWakeCase(bool HasCard = true, bool HandsOff = false, bool AgentRunning = false);
