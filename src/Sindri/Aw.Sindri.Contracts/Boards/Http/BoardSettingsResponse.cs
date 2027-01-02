namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Response wrapping updated board settings (issue 5248).</summary>
public sealed record BoardSettingsResponse(BoardRow Board, long Sequence);
