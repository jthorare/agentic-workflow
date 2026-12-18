namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Request body for POST /sindri/boards/{board}/wall (boards spec PR 12).</summary>
/// <param name="Board">The board id.</param>
/// <param name="Rebuild">True when rebuilding an existing horizontal Rex Wall session.</param>
internal sealed record SyncRexWallBody(string Board, bool Rebuild = false);
