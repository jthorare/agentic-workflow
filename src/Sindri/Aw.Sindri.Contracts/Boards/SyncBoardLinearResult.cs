namespace Aw.Sindri.Contracts.Boards;

/// <summary>The answer of POST /sindri/boards/{board}/sync-linear (issue 5524).</summary>
/// <param name="BoardId">The board that was synced.</param>
/// <param name="ProjectKey">The resolved Linear project key.</param>
/// <param name="Added">Cards newly created.</param>
/// <param name="Updated">Existing cards updated or moved.</param>
/// <param name="Skipped">Issues unchanged, canceled off-board, or hands-off.</param>
/// <param name="Total">Total Linear issues read for the project.</param>
/// <param name="Sequence">Highest ledger sequence written, or null when nothing changed.</param>
public sealed record SyncBoardLinearResult(string BoardId, string? ProjectKey, int Added, int Updated, int Skipped, int Total, long? Sequence = null);
