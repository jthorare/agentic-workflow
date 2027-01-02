namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The block Rex focused and the session it belongs to.</summary>
/// <param name="Block">The block id.</param>
/// <param name="Session">The session id Rex gave for it (the top-level 'session_id' of its answer).</param>
public sealed record FocusRexSessionResponse(string Block, string Session);
