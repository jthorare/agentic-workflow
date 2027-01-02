namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The answer of POST /sindri/agents/bring-back.</summary>
/// <param name="Cards">The cards whose agents were asked to come back; empty when nobody was left to ask.</param>
internal sealed record BringAgentsBackResult(IReadOnlyList<string>? Cards = null);
