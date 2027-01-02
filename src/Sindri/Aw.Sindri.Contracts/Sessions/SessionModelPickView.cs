namespace Aw.Sindri.Contracts.Sessions;

/// <summary>What can be picked for a session's next turn (issue 5696).</summary>
/// <param name="Model">The model the session was started with, or null for the agent's default.</param>
/// <param name="Pending">What takes over once the turn ends, or null.</param>
/// <param name="LockedBy">Why nothing can be picked now, or null.</param>
public sealed record SessionModelPickView(string? Model = null, ModelPickView? Pending = null, string? LockedBy = null);
