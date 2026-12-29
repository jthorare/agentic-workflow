using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>What every run works with.</summary>
/// <param name="Records">The records of open runs.</param>
/// <param name="Processes">The processes of this computer.</param>
/// <param name="Ports">The free ports.</param>
/// <param name="Scrubber">Takes known kinds of secrets out of the lines.</param>
/// <param name="Limits">How long a run waits.</param>
/// <param name="Clock">The time.</param>
/// <param name="Environment">Sindri's own variables, of which a step gets a few.</param>
internal sealed record WorkshopRunParts(WorkshopRunRecords Records, IWorkshopProcesses Processes, WorkshopPortPool Ports, ITextScrubber Scrubber, WorkshopLimits Limits, TimeProvider Clock, IReadOnlyDictionary<string, string> Environment);
