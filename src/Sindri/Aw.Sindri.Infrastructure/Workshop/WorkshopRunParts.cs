using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Learn;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>What every run works with.</summary>
/// <param name="Records">The records of open runs.</param>
/// <param name="Processes">The processes of this computer.</param>
/// <param name="Ports">The free ports.</param>
/// <param name="Scrubber">Takes known kinds of secrets out of the lines.</param>
/// <param name="Limits">How long a run waits.</param>
/// <param name="Clock">The time.</param>
/// <param name="Environment">Sindri's own variables, of which a step gets a few.</param>
/// <param name="Routes">The optional probe for the open page.</param>
/// <param name="Proxy">Optional loopback reverse proxy and PostHog stand-in factory.</param>
/// <param name="Otel">Optional loopback OTLP/HTTP JSON span receiver factory.</param>
internal sealed record WorkshopRunParts(
    WorkshopRunRecords Records,
    IWorkshopProcesses Processes,
    WorkshopPortPool Ports,
    ITextScrubber Scrubber,
    WorkshopLimits Limits,
    TimeProvider Clock,
    IReadOnlyDictionary<string, string> Environment,
    IWorkshopRouteProber? Routes = null,
    IWorkshopProxy? Proxy = null,
    IWorkshopOtelReceiver? Otel = null)
{
    internal async Task Learn(Func<WorkshopRun> current, WorkshopPlan plan, CancellationToken cancellationToken)
    {
        if (Routes is null || current() is not { State: WorkshopRunState.Ready, Url: { } url } run)
        {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await Routes.Probe(run.Worktree, new Uri(url), plan.Steps.Single(static s => s.Open).Dir, limit.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            // A probe timeout or an unwritable cache must not stop the app.
        }
    }
}
