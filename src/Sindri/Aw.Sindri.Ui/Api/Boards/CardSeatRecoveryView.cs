namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What a seat does after a restart of Sindri (docs/teams/linux/seams.md section 4).</summary>
internal sealed record CardSeatRecoveryView(string State = "", string? Conversation = null);
