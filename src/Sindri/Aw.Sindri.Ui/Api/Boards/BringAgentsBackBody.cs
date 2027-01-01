namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The body of POST /sindri/agents/bring-back.</summary>
/// <param name="At">The group's time, as the read gave it.</param>
internal sealed record BringAgentsBackBody(DateTimeOffset At);
