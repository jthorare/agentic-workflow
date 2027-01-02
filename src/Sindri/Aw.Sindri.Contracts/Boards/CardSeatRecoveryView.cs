namespace Aw.Sindri.Contracts.Boards;

/// <summary>What a seat does after a restart of Sindri (docs/teams/linux/seams.md section 4).</summary>
public sealed record CardSeatRecoveryView(string State = "", string? Conversation = null);
