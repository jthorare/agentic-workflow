namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The runs.</summary>
/// <param name="Runs">The runs, oldest first.</param>
public sealed record ListWorkshopRunsResponse(IReadOnlyList<WorkshopRun> Runs);
