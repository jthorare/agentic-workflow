using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.ListWorkshopRuns;

/// <summary>The runs.</summary>
/// <param name="Runs">The runs, oldest first.</param>
internal sealed record ListWorkshopRunsResponse(IReadOnlyList<WorkshopRun> Runs);
