using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshopRun;

/// <summary>One run: each step, its port and its last lines.</summary>
/// <param name="Run">The run's id.</param>
internal sealed record GetWorkshopRunRequest(string Run) : IQuery<WorkshopRun>;
