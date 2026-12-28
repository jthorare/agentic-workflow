using Aw.CodeIndex.Core;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.CodeIndexJobs;

/// <summary>What a run of a code index service answers while the profile turns the code index off.</summary>
internal static class CodeIndexOff
{
    /// <summary>A tick is quiet, so nothing lands in needs-you; a run someone asked for is refused and names the key.</summary>
    internal static Result<ScheduledResult> Run(ScheduledRun run, ServiceName service) =>
        run.Manual
            ? CodeIndexErrors.IndexOff.With($"{service.Value}: nothing is built or embedded (fix: set index.code.enabled: true in the profile)")
            : new ScheduledResult(Idle: true, "off: index.code.enabled is false");
}
