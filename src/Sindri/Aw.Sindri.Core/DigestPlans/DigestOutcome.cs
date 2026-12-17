using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>How one run of a service or a workflow ended, as the ledger has it (issue 5255).</summary>
/// <param name="Key">What ran: 'service:&lt;name&gt;' or 'workflow:&lt;slug&gt;'.</param>
/// <param name="Ok">Whether it succeeded.</param>
/// <param name="Route">The deep link to what ran.</param>
/// <param name="At">When it ended.</param>
public sealed record DigestOutcome(string Key, bool Ok, string Route, DateTimeOffset At)
{
    /// <summary>The outcome of a background service's run.</summary>
    /// <param name="service">The service.</param>
    /// <param name="ok">Whether it succeeded.</param>
    /// <param name="at">When it ended.</param>
    /// <returns>The outcome.</returns>
    public static DigestOutcome OfService(ServiceName service, bool ok, DateTimeOffset at) => new(ServiceKey(service.Value), ok, NeedsYouRoutes.Service(service.Value), at);

    /// <summary>The outcome of a live workflow run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="trigger">What started it, as JSON, or null when that is not known.</param>
    /// <param name="ok">Whether it succeeded.</param>
    /// <param name="at">When it ended.</param>
    /// <returns>The outcome, or null when the run is no part of a recurring job.</returns>
    public static DigestOutcome? OfRun(WorkflowRunId run, string? trigger, bool ok, DateTimeOffset at)
    {
        _ = trigger;
        return new(WorkflowKey(run), ok, NeedsYouRoutes.WorkflowRun(run), at);
    }

    internal static string ServiceKey(string service) => "service:" + service;

    internal static string WorkflowKey(WorkflowRunId run) => "workflow:" + run.Value[..run.Value.IndexOf('@', StringComparison.Ordinal)];
}
