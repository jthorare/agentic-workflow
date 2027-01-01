using Aw.Workshop.Core;

namespace Aw.Sindri.Features.ListWorkshopRuns;

/// <summary>The runs.</summary>
/// <param name="Runs">The runs, oldest first.</param>
internal sealed record ListWorkshopRunsResponse(IReadOnlyList<WorkshopRun> Runs);
