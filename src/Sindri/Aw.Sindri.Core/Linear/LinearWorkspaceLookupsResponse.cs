namespace Aw.Sindri.Core.Linear;

/// <summary>
/// What the Linear filters offer, for every picked team at once (GET /sindri/linear/lookups, issue 5257). Every value is a Linear id, so a renamed entry keeps its value and two entries of one name stay apart.
/// Empty lists mean an empty workspace only when <paramref name="Connected"/> is true, <paramref name="SyncedAt"/> is set and <paramref name="Failed"/> doesn't name their part.
/// </summary>
/// <param name="Connected">False when no Linear source is set up: every list is empty and nothing failed.</param>
/// <param name="Viewer">Who "you" is; null until the viewer step has run.</param>
/// <param name="Workspace">The workspace the choices are from; null until a sync stored its key.</param>
/// <param name="SyncedAt">The oldest last whole read of the parts; null while a part still waits for its first read. A part that failed and was never read is in <paramref name="Failed"/> and doesn't count here.</param>
/// <param name="Teams">The picked teams with their states, members, labels and cycles; a team never synced has a null id and empty lists.</param>
/// <param name="Projects">The projects by name.</param>
/// <param name="Initiatives">The initiatives by name.</param>
/// <param name="Failed">The parts whose last read failed; their lists above are the last stored ones.</param>
public sealed record LinearWorkspaceLookupsResponse(
    bool Connected,
    LinearPerson? Viewer,
    LinearWorkspaceRef? Workspace,
    DateTimeOffset? SyncedAt,
    IReadOnlyList<LinearWorkspaceTeam> Teams,
    IReadOnlyList<LinearProjectOption> Projects,
    IReadOnlyList<LinearInitiativeOption> Initiatives,
    IReadOnlyList<LinearPartFailure> Failed);
