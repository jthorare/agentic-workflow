namespace Aw.Sindri.Contracts.Boards;

/// <summary>What POST /sindri/rex/focus answers.</summary>
/// <param name="Block">The block Rex focused.</param>
/// <param name="Session">The Rex session it belongs to.</param>
public sealed record FocusRexResult(string Block, string Session);
