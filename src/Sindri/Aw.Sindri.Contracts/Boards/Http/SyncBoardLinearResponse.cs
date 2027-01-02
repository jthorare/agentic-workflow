using Aw.Sindri.Contracts.Ids;
namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Result of syncing a project-backed board with its Linear project (issue 5524).</summary>
/// <param name="BoardId">The board that was synced.</param>
/// <param name="ProjectKey">The resolved canonical Linear project key ('linear:project/&lt;id&gt;'); null for an assigned-to-me board.</param>
/// <param name="Added">Cards newly created on the board.</param>
/// <param name="Updated">Existing cards whose title, issue key, or column changed.</param>
/// <param name="Skipped">Issues left unchanged, canceled and not on board, or protected by hands-off.</param>
/// <param name="Total">Total Linear issues read for the project.</param>
/// <param name="Source">'project' or 'assignedToMe'.</param>
/// <param name="Removed">Cards that left an assigned-to-me board; their rows are kept.</param>
/// <param name="Sequence">Highest ledger sequence written during the sync, or null when nothing changed.</param>
public sealed record SyncBoardLinearResponse(
    BoardId BoardId,
    string? ProjectKey,
    int Added,
    int Updated,
    int Skipped,
    int Total,
    long? Sequence = null,
    string Source = "project",
    int Removed = 0);
