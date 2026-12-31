namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/rex/focus: either an existing Rex block id or a live Sindri session ref.</summary>
/// <param name="Block">The Rex block to focus, or null when opening by session.</param>
/// <param name="Session">The live session ref ('provider/id' or owned launch session id), or null when focusing a block.</param>
public sealed record FocusRexBody(string? Block = null, string? Session = null);
