namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The answer of POST /sindri/agents/bring-back.</summary>
/// <param name="Cards">The cards whose agents come back; empty when somebody pressed before.</param>
internal sealed record BringAgentsBackResult(IReadOnlyList<string>? Cards = null);
