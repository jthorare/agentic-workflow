using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.StopWorkshop;

/// <summary>Ends a run and everything it started.</summary>
/// <param name="Run">The run's id.</param>
internal sealed record StopWorkshopRequest(string Run) : ICommand<WorkshopRun>;
