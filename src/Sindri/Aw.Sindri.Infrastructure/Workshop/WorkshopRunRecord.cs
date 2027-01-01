namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>What is on disk while a run is open, so the next start of Sindri can end what a crash left behind.</summary>
/// <param name="Id">The run's id: the mark each of its processes has in its environment.</param>
/// <param name="Boot">The start of the computer it belongs to; after another one none of its processes can be left.</param>
/// <param name="Repo">The repo's name.</param>
/// <param name="Worktree">The checkout; empty when the record was damaged.</param>
/// <param name="StartedAt">When the run began.</param>
/// <param name="Processes">The steps' processes.</param>
internal sealed record WorkshopRunRecord(string Id, string Boot, string Repo, string Worktree, DateTimeOffset StartedAt, IReadOnlyList<WorkshopRunProcess> Processes);
